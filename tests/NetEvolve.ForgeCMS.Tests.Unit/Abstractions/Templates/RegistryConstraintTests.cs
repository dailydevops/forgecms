namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class RegistryConstraintTests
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
            "ConstraintProbe",
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );
        return [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id)];
    }

    [Test]
    public async Task Use_ComponentInheritsSlot_Compiles()
    {
        var errors = Compile(
            """
            public sealed class MyCard : PostCard;
            public static class P { public static void Run(IForgeTemplateRegistry r) => r.Use<PostCard, MyCard>(); }
            """
        );

        _ = await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task Use_ComponentOfOtherModel_FailsWithCS0311()
    {
        var errors = Compile(
            """
            public sealed class MyList : PostList;
            public static class P { public static void Run(IForgeTemplateRegistry r) => r.Use<PostCard, MyList>(); }
            """
        );

        _ = await Assert.That(errors).IsEquivalentTo(["CS0311"]);
    }

    [Test]
    public async Task Use_SlotIsNotAComponent_Fails()
    {
        var errors = Compile(
            """
            public static class P { public static void Run(IForgeTemplateRegistry r) => r.Use<string, string>(); }
            """
        );

        _ = await Assert.That(errors).IsNotEmpty();
    }

    [Test]
    public async Task Use_SiteLayoutComponent_Compiles()
    {
        var errors = Compile(
            """
            public sealed class MyRoot : SiteLayout;
            public static class P { public static void Run(IForgeTemplateRegistry r) => r.Use<SiteLayout, MyRoot>(); }
            """
        );

        _ = await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task Use_PageLayoutComponentForSiteLayout_FailsWithCS0311()
    {
        var errors = Compile(
            """
            public sealed class MyPage : PageLayout;
            public static class P { public static void Run(IForgeTemplateRegistry r) => r.Use<SiteLayout, MyPage>(); }
            """
        );

        _ = await Assert.That(errors).IsEquivalentTo(["CS0311"]);
    }
}
