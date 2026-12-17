namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class ForgeDirectiveTests
{
    private static string[] Compile(string code)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var source = $$"""
            using NetEvolve.ForgeCMS.Abstractions.Templates;
            {{code}}
            """;
        var compilation = CSharpCompilation.Create(
            "DirectiveProbe",
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );
        return [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id)];
    }

    [Test]
    public async Task NoteDirective_InheritanceChain_GoesThroughForgeDirective()
    {
        var directive = typeof(NoteDirective).BaseType;
        var template = directive?.BaseType;

        _ = await Assert.That(directive).IsEqualTo(typeof(ForgeDirective<NoteModel>));
        _ = await Assert.That(template).IsEqualTo(typeof(ForgeTemplate<NoteModel>));
    }

    [Test]
    public async Task DirectiveConstraint_NoteDirective_Compiles()
    {
        var errors = Compile(
            """
            public static class P { public static void Run<T>() where T : ForgeDirective<NoteModel> { } public static void Call() => Run<NoteDirective>(); }
            """
        );

        _ = await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task DirectiveConstraint_PlainTemplate_FailsWithCS0311()
    {
        var errors = Compile(
            """
            public abstract class PlainNote : ForgeTemplate<NoteModel>;
            public static class P { public static void Run<T>() where T : ForgeDirective<NoteModel> { } public static void Call() => Run<PlainNote>(); }
            """
        );

        _ = await Assert.That(errors).IsEquivalentTo(["CS0311"]);
    }
}
