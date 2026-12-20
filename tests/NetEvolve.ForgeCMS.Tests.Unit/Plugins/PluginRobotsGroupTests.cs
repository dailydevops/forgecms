namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

public class PluginRobotsGroupTests
{
    private static (ForgePluginBuilder Builder, ForgePluginRegistration Registration) Create()
    {
        var registration = new ForgePluginRegistration(typeof(AlphaPlugin), "alpha");
        return (new ForgePluginBuilder(registration), registration);
    }

    [Test]
    public async Task AddRobotsGroup_StoresTheGroupsInOrder_AndReturnsTheBuilder()
    {
        var (builder, registration) = Create();

        var returned = builder
            .AddRobotsGroup("*", [new(RobotsRuleKind.Disallow, "/a/")])
            .AddRobotsGroup("bot", [new(RobotsRuleKind.Allow, "/b/"), new(RobotsRuleKind.Disallow, "/c/")]);

        _ = await Assert.That(returned).IsSameReferenceAs(builder);
        _ = await Assert.That(registration.RobotsGroups.Select(g => g.UserAgent)).IsEquivalentTo(["*", "bot"]);
        _ = await Assert
            .That(registration.RobotsGroups[1].Rules)
            .IsEquivalentTo([
                new RobotsRule(RobotsRuleKind.Allow, "/b/"),
                new RobotsRule(RobotsRuleKind.Disallow, "/c/"),
            ]);
    }

    [Test]
    public async Task AddRobotsGroup_CopiesTheRules_SoALaterChangeOfTheListHasNoEffect()
    {
        var (builder, registration) = Create();
        var rules = new List<RobotsRule> { new(RobotsRuleKind.Disallow, "/a/") };

        _ = builder.AddRobotsGroup("*", rules);
        rules.Add(new(RobotsRuleKind.Disallow, "/later/"));

        _ = await Assert.That(registration.RobotsGroups.Single().Rules.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AddRobotsGroup_DoesNotJudgeTheContent_TheCoreDoesWhenItBuildsTheDocument()
    {
        var (builder, registration) = Create();

        _ = builder.AddRobotsGroup("bad agent\r\n", [new(RobotsRuleKind.Disallow, "no slash")]);

        _ = await Assert.That(registration.RobotsGroups.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AddRobotsGroup_NullArguments_Throw()
    {
        var (builder, registration) = Create();

        _ = await Assert.That(() => builder.AddRobotsGroup(null!, [])).Throws<ArgumentNullException>();
        _ = await Assert.That(() => builder.AddRobotsGroup("*", null!)).Throws<ArgumentNullException>();
        _ = await Assert.That(() => builder.AddRobotsGroup("*", [null!])).Throws<ArgumentNullException>();
        _ = await Assert.That(registration.RobotsGroups).IsEmpty();
    }
}
