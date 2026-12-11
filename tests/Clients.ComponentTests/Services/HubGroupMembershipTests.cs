using K7.Clients.Shared.Services;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class HubGroupMembershipTests
{
    private const string Group = "admin";

    [Test]
    public void Leave_ShouldKeepTheGroup_WhileAnotherOwnerListens()
    {
        var membership = new HubGroupMembership();
        var navigation = new object();
        var panel = new object();
        membership.Join(Group, navigation);
        membership.Join(Group, panel);

        membership.Leave(Group, panel).Should().BeFalse("the navigation still listens");
        membership.Contains(Group).Should().BeTrue();

        membership.Leave(Group, navigation).Should().BeTrue();
        membership.Contains(Group).Should().BeFalse();
    }

    [Test]
    public void Join_ShouldCountAnOwnerOnce_HoweverOftenItJoins()
    {
        var membership = new HubGroupMembership();
        var panel = new object();
        membership.Join(Group, panel);
        membership.Join(Group, panel);

        membership.Leave(Group, panel).Should().BeTrue();
    }

    [Test]
    public void Leave_ShouldNotTakeTheGroupFromOthers_WhenTheOwnerNeverJoined()
    {
        var membership = new HubGroupMembership();
        var navigation = new object();
        membership.Join(Group, navigation);

        membership.Leave(Group, new object()).Should().BeFalse();
        membership.Contains(Group).Should().BeTrue();
    }

    [Test]
    public void Leave_ShouldSayNobodyListens_ForAGroupNeverJoined() =>
        new HubGroupMembership().Leave(Group, new object()).Should().BeTrue();
}
