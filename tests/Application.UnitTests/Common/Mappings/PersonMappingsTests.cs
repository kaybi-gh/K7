using K7.Server.Application.Common.Mappings;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Metadatas.PersonRoles;
using K7.Shared.Dtos.Entities.PersonRoles;

namespace K7.Server.Application.UnitTests.Common.Mappings;

public class PersonMappingsTests
{
    [Test]
    public void CrewMember_ShouldKeepItsJobApartFromItsDepartment()
    {
        var role = new CrewMember
        {
            Id = Guid.NewGuid(),
            Department = "Production",
            Job = "Producer",
            Person = new Person { Id = Guid.NewGuid(), Name = "Someone" },
            Media = new Movie { Id = Guid.NewGuid(), Title = "Title" }
        };

        var lite = (LiteCrewMemberDto)role.ToLitePersonRoleDto();
        lite.Department.Should().Be("Production");
        lite.Job.Should().Be("Producer");

        var full = (CrewMemberDto)role.ToPersonRoleDto();
        full.Department.Should().Be("Production");
        full.Job.Should().Be("Producer");
    }
}
