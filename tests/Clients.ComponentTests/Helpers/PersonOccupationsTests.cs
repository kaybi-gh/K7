using K7.Clients.Shared.Helpers;
using K7.Shared.Dtos.Entities.PersonRoles;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class PersonOccupationsTests
{
    [Test]
    public void Of_ShouldPutTheMostFrequentFirst_WhenSomeoneDoesSeveralThings()
    {
        PersonRoleDto[] roles =
        [
            new ActorDto(),
            new CrewMemberDto { Department = "Directing" },
            new CrewMemberDto { Department = "directing" }
        ];

        PersonOccupations.Of(roles).Should().Equal(PersonOccupation.Directing, PersonOccupation.Acting);
    }

    [Test]
    public void Of_ShouldLeaveOutWhatItCannotName()
    {
        PersonOccupations.Of([new CrewMemberDto { Department = "Camera" }, new CrewMemberDto()]).Should().BeEmpty();
    }
}
