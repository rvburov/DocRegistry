namespace DocRegistry.Core;

/// <summary>Имена и порядок столбцов выгрузки doc-registry-bot.</summary>
public static class JournalSchema
{
    public const string Registered = "Зарегистрирован";
    public const string Canceled = "Аннулирован";

    public static IReadOnlyList<string> Columns { get; } = Array.AsReadOnly(new[]
    {
        "Наименование",
        "Обозначение",
        "Проект",
        "Дата регистрации",
        "ФИО регистрирующего",
        "Подразделение регистрирующего",
        "Актуальность",
        "Отметка учета",
        "Примечание первичное",
        "Примечание краткая характеристика",
    });

    public static string NormalizeDesignation(string text)
    {
        const string latin = "ABCEHKMOPTXY";
        const string russian = "АВСЕНКМОРТХУ";
        var normalized = text.Trim().ToUpperInvariant();
        if (normalized.AsSpan().IndexOfAny(latin) < 0) return normalized;
        var letters = normalized.ToCharArray();
        for (var index = 0; index < letters.Length; index++)
        {
            var position = latin.IndexOf(letters[index]);
            if (position >= 0) letters[index] = russian[position];
        }
        return new string(letters);
    }
}
