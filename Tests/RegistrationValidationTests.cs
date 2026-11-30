using DocRegistry.Core;

namespace DocRegistry.Tests;

public sealed class RegistrationValidationTests
{
    private static readonly RegistrationInput Valid = new("АБВГ", "301121", "Корпус", "Проект", "Иванов Иван Иванович");

    [Theory]
    [InlineData("", false)]
    [InlineData("Иванов И. И.", false)]
    [InlineData("Иванов Иван", false)]
    [InlineData("Иванов Иван 123", false)]
    [InlineData("Иванов Иван Иванович", true)]
    [InlineData("Иванов-Петров Иван Иванович", true)]
    [InlineData("  Иванов   Иван\tИванович  ", true)]
    public void Fio_feedback_matches_the_validation_used_when_writing(string fio, bool accepted)
    {
        var input = Valid with { Fio = fio };
        var errors = input.ValidationErrors();
        if (accepted)
        {
            Assert.Empty(errors);
            Assert.NotNull(input.Validated());
        }
        else
        {
            var error = Assert.Single(errors);
            Assert.Equal(RegistrationField.Fio, error.Field);
            Assert.Contains("Иванов Иван Иванович", error.Message);
            Assert.Equal(error.Message, Assert.Throws<JournalException>(() => input.Validated()).Message);
        }
    }

    [Fact]
    public void Every_required_field_gets_a_separate_message_with_a_correct_example()
    {
        var errors = new RegistrationInput("1234", "123", " ", "", "И. И.", BaseNumber: 0).ValidationErrors();
        Assert.Equal(new[] { RegistrationField.Fio, RegistrationField.Org, RegistrationField.Eskd,
            RegistrationField.Name, RegistrationField.Project, RegistrationField.Number }, errors.Select(error => error.Field));
        foreach (var example in new[] { "Иванов Иван Иванович", "АБВГ", "301121", "Корпус привода", "Редуктор Р-12", "001" })
            Assert.Contains(errors, error => error.Message.Contains(example));
    }

    [Fact]
    public void Normalized_input_and_empty_optional_fields_are_valid()
    {
        var input = Valid with { Org = " abce ", Eskd = " 301121 ", Name = " Корпус ", Project = " Проект " };
        Assert.Empty(input.ValidationErrors());
        var normalized = input.Validated();
        Assert.Equal("АВСЕ", normalized.Org);
        Assert.Equal("301121", normalized.Eskd);
        Assert.Equal("", normalized.Division);
        Assert.Equal("", normalized.Accounting);
        Assert.Equal("", normalized.FirstUse);
        Assert.Equal("", normalized.Summary);
    }
}
