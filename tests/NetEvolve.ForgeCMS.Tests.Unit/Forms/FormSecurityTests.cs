namespace NetEvolve.ForgeCMS.Tests.Unit.Forms;

using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Forms;

public class FormSecurityTests
{
    internal sealed class Inquiry
    {
        [Required(ErrorMessage = "name needed")]
        public string Name { get; set; } = string.Empty;

        public int Count { get; set; } = 7;

        public int? Age { get; set; }

        public bool Flag { get; set; }

        public DayOfWeek Day { get; set; } = DayOfWeek.Friday;
    }

    private sealed class Whole : IValidatableObject
    {
        public string Name { get; set; } = string.Empty;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
            [new ValidationResult("whole form"), new ValidationResult(null, [nameof(Name)])];
    }

    private static (Inquiry Form, Dictionary<string, IReadOnlyList<string>> Errors) Bind(
        params (string Name, string Value)[] fields
    )
    {
        var registration = new FormRegistration<Inquiry>("inquiry");
        var form = new Inquiry();
        var errors = FormBinder.BindAndValidate(
            registration,
            form,
            new FormCollection(fields.ToDictionary(f => f.Name, f => new StringValues(f.Value)))
        );
        return (form, errors);
    }

    [Test]
    public async Task Bind_ConvertsEveryType()
    {
        var (form, errors) = Bind(("Name", "Ada"), ("Count", "3"), ("Age", "40"), ("Flag", "on"), ("Day", "monday"));

        _ = await Assert.That(errors).IsEmpty();
        _ = await Assert.That(form.Name).IsEqualTo("Ada");
        _ = await Assert.That(form.Count).IsEqualTo(3);
        _ = await Assert.That(form.Age).IsEqualTo(40);
        _ = await Assert.That(form.Flag).IsTrue();
        _ = await Assert.That(form.Day).IsEqualTo(DayOfWeek.Monday);
    }

    [Test]
    public async Task Bind_FieldsNotPosted_KeepEmptyValues()
    {
        var (form, errors) = Bind();

        _ = await Assert.That(errors.Keys).IsEquivalentTo(["Name"]);
        _ = await Assert.That(errors["Name"]).IsEquivalentTo(["name needed"]);
        _ = await Assert.That(form.Count).IsEqualTo(0);
        _ = await Assert.That(form.Age).IsNull();
        _ = await Assert.That(form.Flag).IsFalse();
    }

    [Test]
    public async Task Bind_UncheckedCheckbox_IsFalse()
    {
        var (form, _) = Bind(("Name", "a"), ("Flag", "False"));

        _ = await Assert.That(form.Flag).IsFalse();
    }

    [Test]
    [Arguments("Count", "x")]
    [Arguments("Count", "99999999999999999999")]
    [Arguments("Count", " ")]
    [Arguments("Age", "x")]
    [Arguments("Day", "someday")]
    [Arguments("Day", "42")]
    public async Task Bind_InvalidValue_IsOneError(string field, string value)
    {
        var (_, errors) = Bind(("Name", "a"), (field, value));

        _ = await Assert.That(errors.Keys).IsEquivalentTo([field]);
        _ = await Assert.That(errors[field]).IsEquivalentTo(["The value is not valid."]);
    }

    [Test]
    public async Task Bind_BlankOptionalField_IsNull()
    {
        var (form, errors) = Bind(("Name", "a"), ("Age", " "));

        _ = await Assert.That(errors).IsEmpty();
        _ = await Assert.That(form.Age).IsNull();
    }

    [Test]
    public async Task Bind_ErrorsWithoutMemberOrMessage_AreKept()
    {
        var errors = FormBinder.BindAndValidate(
            new FormRegistration<Whole>("whole"),
            new Whole(),
            FormCollection.Empty
        );

        _ = await Assert.That(errors[string.Empty]).IsEquivalentTo(["whole form"]);
        _ = await Assert.That(errors["Name"]).IsEquivalentTo(["The value is not valid."]);
    }

    private static readonly DateTimeOffset Start = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);

    private static FormToken Tokens(IDataProtectionProvider provider, FakeTimeProvider time) => new(provider, time);

    [Test]
    public async Task Token_RoundTripsFormTimeAndPage()
    {
        var time = new FakeTimeProvider(Start);
        var tokens = Tokens(new EphemeralDataProtectionProvider(), time);
        var token = tokens.Create("contact", "/a|b");

        var read = tokens.TryRead(token, "contact", out var issued, out var page);

        _ = await Assert.That(read).IsTrue();
        _ = await Assert.That(issued).IsEqualTo(Start);
        _ = await Assert.That(page).IsEqualTo("/a|b");
    }

    [Test]
    public async Task Token_OfAnotherFormKeyOrFuture_IsRefused()
    {
        var time = new FakeTimeProvider(Start);
        var provider = new EphemeralDataProtectionProvider();
        var tokens = Tokens(provider, time);
        var token = tokens.Create("contact", "/a");
        var earlier = Tokens(provider, new FakeTimeProvider(Start.AddTicks(-1)));

        _ = await Assert.That(tokens.TryRead(token, "other", out _, out _)).IsFalse();
        _ = await Assert.That(tokens.TryRead(null, "contact", out _, out _)).IsFalse();
        _ = await Assert.That(tokens.TryRead("", "contact", out _, out _)).IsFalse();
        _ = await Assert.That(tokens.TryRead(token + "x", "contact", out _, out var page)).IsFalse();
        _ = await Assert.That(page).IsEmpty();
        _ = await Assert.That(earlier.TryRead(token, "contact", out _, out _)).IsFalse();
        _ = await Assert
            .That(Tokens(new EphemeralDataProtectionProvider(), time).TryRead(token, "contact", out _, out _))
            .IsFalse();
    }

    [Test]
    [Arguments("")]
    [Arguments("https://evil.example/")]
    [Arguments("//evil.example")]
    [Arguments("/\\evil.example")]
    [Arguments("/a\nb")]
    public async Task Token_WithAPageThatIsNotLocal_IsRefused(string page)
    {
        var tokens = Tokens(new EphemeralDataProtectionProvider(), new FakeTimeProvider(Start));

        _ = await Assert.That(tokens.TryRead(tokens.Create("contact", page), "contact", out _, out _)).IsFalse();
    }
}
