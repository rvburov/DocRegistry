using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DocRegistry.Core;

namespace DocRegistry;

public sealed partial class MainWindow : Window
{
    private readonly CsvJournal _journalService = new();
    private readonly UserSettingsStore _settings;
    private JournalIndex? _journal;
    private bool _initialized;
    private bool _busy;
    private bool _rebuilding;
    private bool _catalogReady;
    private int _searchVersion;
    private string _series = "";
    private CancellationTokenSource? _operationCancellation;
    private RegistrationInput? _renderedInput;
    private string? _catalogQuery;
    private string? _acceptedEskd;

    public MainWindow() : this(new UserSettingsStore()) { }

    public MainWindow(UserSettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();
        var saved = settings.Load();
        JournalPathBox.Text = saved.JournalPath;
        OrgBox.Text = saved.Org;
        FioBox.Text = saved.Fio;
        DivisionBox.Text = saved.Division;
        _initialized = true;
        Opened += OnOpened;
        Closing += OnClosing;
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        var initialPath = JournalPathBox.Text;
        try
        {
            await Task.Run(EskdCatalog.Warmup);
            _catalogReady = true;
            await SearchCatalog();
        }
        catch (Exception error)
        {
            CatalogHint.Text = "Ошибка справочника. " + error.Message;
            CatalogEmpty.Text = "Справочник ЕСКД недоступен.";
        }
        if (_journal is null && !string.IsNullOrWhiteSpace(initialPath) && initialPath == JournalPathBox.Text)
            await LoadJournal();
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Выберите CSV журнала регистрации",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Журнал CSV") { Patterns = ["*.csv"] }],
            });
            if (files.Count == 0) return;
            var path = files[0].TryGetLocalPath();
            if (path is null) throw new JournalException("Выберите файл в локальной или общей папке.");
            JournalPathBox.Text = path;
            await LoadJournal();
        }
        catch (Exception error) { ShowError(error); }
    }

    private async void OnPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await LoadJournal();
    }

    private void OnPathChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_initialized || _busy) return;
        if (_journal is not null && JournalPathBox.Text?.Trim() == _journal.Path) return;
        _journal = null;
        RefreshNumbers();
        UpdateState();
    }

    private async Task LoadJournal()
    {
        if (_busy) return;
        var path = JournalPathBox.Text?.Trim() ?? "";
        SetBusy(true);
        _journal = null;
        try
        {
            _journal = await _journalService.LoadIndexAsync(path, OperationProgress(), _operationCancellation!.Token);
            JournalPathBox.Text = _journal.Path;
            RefreshNumbers();
            SetBusy(false);
            var settingsProblem = SaveSettings();
            if (settingsProblem.Length > 0) ShowFeedback(settingsProblem);
        }
        catch (OperationCanceledException)
        {
            RefreshNumbers();
            SetBusy(false);
            ShowFeedback("Чтение журнала отменено.");
        }
        catch (Exception error)
        {
            RefreshNumbers();
            SetBusy(false);
            ShowError(error);
        }
    }

    private void OnSeriesChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_initialized) return;
        if (_renderedInput != CollectInput())
        {
            RefreshNumbers();
            UpdateState();
        }
        if (_catalogReady && EskdBox.Text != _acceptedEskd) _ = SearchCatalog();
    }

    private void OnFormChanged(object? sender, TextChangedEventArgs e)
    {
        if (_initialized && _renderedInput != CollectInput()) UpdateState();
    }

    private void OnNumberChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_initialized && !_rebuilding && _renderedInput != CollectInput()) UpdateState();
    }

    private void RefreshNumbers()
    {
        var org = JournalSchema.NormalizeDesignation(OrgBox.Text ?? "");
        var eskd = EskdBox.Text?.Trim() ?? "";
        var series = Designation.Prefix(org, eskd);
        var keep = series == _series ? (NumberBox.SelectedItem as NumberChoice)?.Number : null;
        _series = series;
        var choices = new List<NumberChoice>();
        if (_journal is not null && org.Length == 4 && EskdCatalog.IsFullCode(eskd))
        {
            var seriesNumbers = _journal.GetSeries(org, eskd);
            if (seriesNumbers.FirstFreeNumber is { } next)
                choices.Add(new NumberChoice(null, $"{next:D3}"));
            var issued = seriesNumbers.Issued;
            AddNumbers(choices, "Без исполнения", issued.Where(item => item.Executions.Count == 0));
            AddNumbers(choices, "С исполнением", issued.Where(item => item.Executions.Count > 0));
        }
        _rebuilding = true;
        NumberBox.ItemsSource = choices;
        NumberBox.SelectedItem = choices.FirstOrDefault(choice => !choice.IsHeader && choice.Number == keep)
            ?? choices.FirstOrDefault(choice => !choice.IsHeader);
        _rebuilding = false;
    }

    private static void AddNumbers(List<NumberChoice> choices, string heading, IEnumerable<IssuedNumber> numbers)
    {
        var items = numbers.ToArray();
        if (items.Length == 0) return;
        choices.Add(new NumberChoice(null, heading, IsHeader: true));
        choices.AddRange(items.Select(item => new NumberChoice(item.Number, $"{item.Number:D3}")));
    }

    private RegistrationInput CollectInput() => new(
        OrgBox.Text ?? "", EskdBox.Text ?? "", NameBox.Text ?? "", ProjectBox.Text ?? "",
        FioBox.Text ?? "", DivisionBox.Text ?? "", AccountingBox.Text ?? "",
        FirstUseBox.Text ?? "", SummaryBox.Text ?? "", (NumberBox.SelectedItem as NumberChoice)?.Number);

    private void UpdateState()
    {
        if (!_initialized || _busy || _rebuilding) return;
        _renderedInput = CollectInput();
        RegisterButton.IsEnabled = false;
        ExecutionBox.ItemsSource = null;
        ExecutionBox.IsEnabled = false;
        PreviewText.Text = "";
        PreviewText.Classes.Remove("registered");
        FeedbackPanel.IsVisible = false;
        try
        {
            if (_journal is null) throw new JournalException("Выберите и загрузите файл журнала CSV.");
            var input = CollectInput();
            var org = JournalSchema.NormalizeDesignation(input.Org);
            if (org.Length == 4 && EskdCatalog.IsFullCode(input.Eskd))
            {
                var seriesNumbers = _journal.GetSeries(org, input.Eskd);
                var selected = NumberBox.SelectedItem as NumberChoice;
                if (selected?.Number is { } number)
                {
                    var execution = seriesNumbers.FirstFreeExecution(number)
                        ?? throw new JournalException("У выбранного документа заняты все исполнения 01–99.");
                    ExecutionBox.ItemsSource = new[] { execution.ToString("D2") };
                    ExecutionBox.SelectedIndex = 0;
                    ExecutionBox.IsEnabled = true;
                    PreviewText.Text = Designation.FormatExecution(org, input.Eskd, number, execution);
                }
                else
                {
                    var free = seriesNumbers.FirstFreeNumber
                        ?? throw new JournalException("В серии заняты все номера 001–999.");
                    PreviewText.Text = Designation.Format(org, input.Eskd, free);
                }
            }
            input.Validated();
            if (NumberBox.SelectedItem is not NumberChoice { IsHeader: false })
                throw new JournalException("Выберите номер документа.");
            RegisterButton.IsEnabled = true;
            ToolTip.SetTip(RegisterButton, null);
        }
        catch (JournalException error) { ToolTip.SetTip(RegisterButton, error.Message); }
    }

    private async void OnRegister(object? sender, RoutedEventArgs e)
    {
        if (_busy || _journal is null) return;
        var input = CollectInput();
        var path = _journal.Path;
        SetBusy(true);
        try
        {
            var result = await _journalService.RegisterIndexedAsync(path, input, DateTimeOffset.Now,
                OperationProgress(), _operationCancellation!.Token);
            _journal = result.Journal;
            if (input.BaseNumber is null)
            {
                _acceptedEskd = null;
                EskdBox.Text = "";
                NameBox.Text = "";
                ProjectBox.Text = "";
                AccountingBox.Text = "";
                FirstUseBox.Text = "";
                SummaryBox.Text = "";
            }
            RefreshNumbers();
            SetBusy(false);
            PreviewText.Text = $"Зарегистрирован {result.Designation}";
            PreviewText.Classes.Add("registered");
            var settingsProblem = SaveSettings();
            if (settingsProblem.Length > 0) ShowFeedback(settingsProblem);
            if (input.BaseNumber is null) EskdBox.Focus();
        }
        catch (OperationCanceledException)
        {
            SetBusy(false);
            ShowFeedback("Регистрация отменена.");
        }
        catch (Exception error)
        {
            SetBusy(false);
            ShowError(error);
        }
    }

    private async Task SearchCatalog()
    {
        var query = EskdBox.Text ?? "";
        if (query == _catalogQuery) return;
        _catalogQuery = query;
        var version = ++_searchVersion;
        var view = await Task.Run(() => EskdCatalog.View(query));
        if (version != _searchVersion) return;
        CatalogList.ItemsSource = view.Rows;
        CatalogList.IsVisible = view.Rows.Count > 0;
        CatalogEmpty.IsVisible = view.Rows.Count == 0;
        CatalogEmpty.Text = "Ничего не нашлось — попробуйте другое слово или введите код цифрами";
        CatalogList.SelectedIndex = view.Rows.Count == 0 ? -1
            : view.Kind == EskdViewKind.Tree ? view.Rows.Count - Math.Max(view.ChildCount, 1) : 0;
        if (view.Rows.Count > 0) CatalogList.ScrollIntoView(0);
        CatalogHint.Text = view.Kind == EskdViewKind.Names
            ? $"Найдено — {view.Total} — щелчок по строке с точками откроет ее ветку"
            : view.Node is null
                ? $"Классификатор ЕСКД, классов — {view.Rows.Count} — щелкните строку, чтобы раскрыть"
                : view.ChildCount == 0
                    ? $"{view.Node.Code} {view.Node.Title} — дальше не раскрывается, код полный"
                    : $"{view.Node.Code} {view.Node.Title} — {EskdCatalog.LevelName(view.Node.Code.Length + 1)} — {view.ChildCount}";
    }

    private void ChooseCatalogEntry()
    {
        if (CatalogList.SelectedItem is not EskdEntry entry) return;
        if (!entry.IsLeaf)
        {
            _acceptedEskd = null;
            EskdBox.Text = entry.Code;
            return;
        }
        _acceptedEskd = entry.Code;
        ++_searchVersion;
        _catalogQuery = null;
        EskdBox.Text = entry.Code;
        NameBox.Text = entry.Name;
        RefreshNumbers();
        UpdateState();
        ProjectBox.Focus();
    }

    private void OnCatalogTapped(object? sender, TappedEventArgs e) => ChooseCatalogEntry();

    private void OnCatalogKeyDown(object? sender, KeyEventArgs e)
    {
        if (ReferenceEquals(sender, EskdBox) && e.Key is Key.Up or Key.Down)
        {
            var delta = e.Key == Key.Down ? 1 : -1;
            CatalogList.SelectedIndex = Math.Clamp(CatalogList.SelectedIndex + delta, 0, Math.Max(0, CatalogList.ItemCount - 1));
            if (CatalogList.SelectedItem is not null) CatalogList.ScrollIntoView(CatalogList.SelectedItem);
            e.Handled = true;
        }
        if (e.Key == Key.Enter)
        {
            ChooseCatalogEntry();
            e.Handled = true;
        }
        if (e.Key == Key.Escape)
        {
            _acceptedEskd = null;
            EskdBox.Text = "";
            e.Handled = true;
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy)
        {
            _operationCancellation = new CancellationTokenSource();
            PreviewText.Text = "";
            PreviewText.Classes.Remove("registered");
            ProgressText.Text = "Подготовка журнала…";
            JournalProgressBar.IsIndeterminate = true;
            CancelOperationButton.IsEnabled = true;
        }
        else
        {
            _operationCancellation?.Dispose();
            _operationCancellation = null;
        }
        ProgressPanel.IsVisible = busy;
        FormPanel.IsEnabled = !busy;
        JournalPathBox.IsEnabled = !busy;
        BrowseButton.IsEnabled = !busy;
        RegisterButton.IsEnabled = false;
        if (!busy) UpdateState();
    }

    private IProgress<JournalProgress> OperationProgress()
    {
        var operation = _operationCancellation;
        return new Progress<JournalProgress>(value =>
        {
            if (!ReferenceEquals(operation, _operationCancellation) || operation!.IsCancellationRequested) return;
            JournalProgressBar.IsIndeterminate = value.Percent is null;
            JournalProgressBar.Value = value.Percent ?? 0;
            var percent = value.Percent is { } number ? $" — {number}%" : "…";
            ProgressText.Text = $"{value.Stage}{percent} · строк — {value.RowsProcessed:N0}";
        });
    }

    private void OnCancelOperation(object? sender, RoutedEventArgs e)
    {
        _operationCancellation?.Cancel();
        CancelOperationButton.IsEnabled = false;
        ProgressText.Text = "Отмена операции…";
    }

    private string SaveSettings()
    {
        var problem = _settings.Save(new UserSettings(_journal?.Path ?? "", OrgBox.Text ?? "",
            FioBox.Text ?? "", DivisionBox.Text ?? ""));
        return problem ?? "";
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_busy)
        {
            e.Cancel = true;
            ShowFeedback("Дождитесь завершения записи CSV.");
            return;
        }
        SaveSettings();
    }

    private void ShowError(Exception error)
    {
        var message = error switch
        {
            JournalException => error.Message,
            FileNotFoundException => "Файл журнала не найден. Проверьте путь к CSV.",
            DirectoryNotFoundException => "Папка журнала недоступна. Проверьте подключение к диску.",
            UnauthorizedAccessException => "Нет доступа к файлу или папке журнала. Проверьте права записи.",
            IOException => "Не удалось прочитать или записать CSV. Проверьте доступ к папке и закройте файл в табличном редакторе. " + error.Message,
            _ => "Ошибка. " + error.Message,
        };
        ShowFeedback(message);
    }

    private void ShowFeedback(string message)
    {
        StatusText.Text = message;
        FeedbackPanel.IsVisible = true;
    }
}

public sealed record NumberChoice(int? Number, string Label, bool IsHeader = false);
