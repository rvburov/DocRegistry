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
        var input = this with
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
        if (input.Org.Length != 4 || !input.Org.All(c => c is >= 'А' and <= 'Я'))
            throw new JournalException("Код организации должен содержать четыре русские буквы.");
        if (!EskdCatalog.IsFullCode(input.Eskd))
            throw new JournalException("Код ЕСКД должен содержать шесть цифр.");
        if (input.Name.Length == 0) throw new JournalException("Заполните наименование.");
        if (input.Project.Length == 0) throw new JournalException("Заполните проект.");
        if (!Regex.IsMatch(input.Fio, @"^\p{L}[\p{L}-]*\p{L} \p{L}[\p{L}-]*\p{L} \p{L}[\p{L}-]*\p{L}$"))
            throw new JournalException("Введите ФИО полностью — фамилию, имя и отчество.");
        if (input.BaseNumber is < Designation.MinNumber or > Designation.MaxNumber)
            throw new JournalException("Номер документа должен быть от 001 до 999.");
        return input;
    }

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

public sealed class JournalException(string message) : Exception(message);

public sealed record RegistrationResult(string Designation, JournalSnapshot Journal);
