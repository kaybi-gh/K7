using K7.Server.Application.Features.Diagnostics.Commands.FixDiagnosticItems;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Diagnostics.Commands;

[TestFixture]
public class FixDiagnosticItemsCommandValidatorTests
{
    private static readonly Guid Known = Guid.NewGuid();

    [TestCase(DiagnosticFixAction.MergeDuplicateExternalIds, true, true)]
    [TestCase(DiagnosticFixAction.MergeDuplicateExternalIds, false, false)]
    [TestCase(DiagnosticFixAction.RefreshMetadata, true, false)]
    public void Validate_ShouldAcceptOnlyAnEntryOfTheMerge_WhenOneIsKept(DiagnosticFixAction action, bool isListed, bool isValid)
    {
        var command = new FixDiagnosticItemsCommand
        {
            EntityIds = [Known],
            Action = action,
            KeepEntityId = isListed ? Known : Guid.NewGuid()
        };

        new FixDiagnosticItemsCommandValidator().Validate(command).IsValid.Should().Be(isValid);
    }
}
