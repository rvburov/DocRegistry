using System.Globalization;
using System.Text.RegularExpressions;

namespace DocRegistry.Core;

public sealed record RegistrationInput(
    string Org,
    string Eskd,
    string Name,
    string Project,
    string Fio,
    string Division = "",
    string Accounting = "",
    string FirstUse = "",
    string Summary = "",
    int? BaseNumber = null)
{
    public RegistrationInput Validated()
    {
        var input = Normalized();
        var errors = input.ValidationErrors();
        if (errors.Count > 0) throw new JournalException(errors[0].Message);
        return input;
    }

    public IReadOnlyList<RegistrationError> ValidationErrors()
    {
        var input = Normalized();
        var errors = new List<RegistrationError>();
        if (!Regex.IsMatch(input.Fio, @"^\p{L}[\p{L}-]*\p{L} \p{L}[\p{L}-]*\p{L} \p{L}[\p{L}-]*\p{L}$"))
            errors.Add(new(RegistrationField.Fio, "ФИО: укажите фамилию, имя и отчество полностью, например Иванов Иван Иванович."));
        if (input.Org.Length != 4 || !input.Org.All(c => c is >= 'А' and <= 'Я'))
            errors.Add(new(RegistrationField.Org, "Код организации: введите 4 русские буквы, например АБВГ."));
        if (!EskdCatalog.IsFullCode(input.Eskd))
            errors.Add(new(RegistrationField.Eskd, "Код ЕСКД: нужны 6 цифр, например 301121. Можно выбрать код в классификаторе."));
        if (input.Name.Length == 0)
            errors.Add(new(RegistrationField.Name, "Наименование: укажите название документа, например Корпус привода."));
        if (input.Project.Length == 0)
            errors.Add(new(RegistrationField.Project, "Проект: укажите проект, например Редуктор Р-12."));
        if (input.BaseNumber is < Designation.MinNumber or > Designation.MaxNumber)
            errors.Add(new(RegistrationField.Number, "Номер документа: выберите номер от 001 до 999."));
        return errors.AsReadOnly();
    }

    private RegistrationInput Normalized() => this with
        {
            Org = JournalSchema.NormalizeDesignation(Org),
            Eskd = Eskd.Trim(),
            Name = Name.Trim(),
            Project = Project.Trim(),
            Fio = Regex.Replace(Fio.Trim(), @"\s+", " "),
            Division = Division.Trim(),
            Accounting = Accounting.Trim(),
            FirstUse = FirstUse.Trim(),
            Summary = Summary.Trim(),
        };

    public string[] ToRow(string designation, DateTimeOffset now)
    {
        var moment = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow"));
        return
        [
            Name, designation, Project,
            moment.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
            Fio, Division, JournalSchema.Registered, Accounting, FirstUse, Summary,
        ];
    }
}

public enum RegistrationField { Journal, Fio, Org, Eskd, Name, Project, Number, Execution }

public sealed record RegistrationError(RegistrationField Field, string Message);

public sealed class JournalException(string message) : Exception(message);

public sealed record RegistrationResult(string Designation, JournalSnapshot Journal);
