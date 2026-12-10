using FluentValidation.TestHelper;
using K7.Server.Application.Features.Medias.Commands.ReidentifyMedia;
using K7.Server.Application.Features.Medias.Commands.UpdateMediaMetadata;
using K7.Server.Domain.Helpers;
using K7.Shared.Dtos.Entities;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

/// <summary>A manual edit cannot keep under "tmdb" a value TMDb never gives.</summary>
[TestFixture]
public class MediaExternalIdValidatorTests
{
    private static UpdateMediaMetadataCommand Edit(params (string Provider, string Value)[] ids) => new()
    {
        Id = Guid.NewGuid(),
        LockedFields = [],
        ExternalIds = [.. ids.Select(id => new ExternalIdEditDto { ProviderName = id.Provider, Value = id.Value })]
    };

    private static ReidentifyMediaCommand Reidentify(string provider, string value) => new()
    {
        MediaId = Guid.NewGuid(),
        SelectedProvider = provider,
        SelectedExternalId = value
    };

    [TestCase("tt0133093")]
    [TestCase("abc")]
    [TestCase("0")]
    [TestCase("-603")]
    [TestCase("0603")]
    public void UpdateMediaMetadata_ShouldRefuseTheValue_WhenATmdbIdIsNotAPositiveNumber(string value)
    {
        var result = new UpdateMediaMetadataCommandValidator().TestValidate(Edit(("imdb", "tt0133093"), ("TMDb", value)));

        result.ShouldHaveValidationErrorFor("ExternalIds[1].Value").WithErrorMessage(MediaExternalIdRules.TmdbIdNotNumberMessage);
        result.ShouldNotHaveValidationErrorFor("ExternalIds[0].Value");
    }

    [Test]
    public void UpdateMediaMetadata_ShouldAcceptTheIds_WhenTheTmdbIdIsANumber()
    {
        var validator = new UpdateMediaMetadataCommandValidator();

        validator.TestValidate(Edit(("tmdb", "603"), ("imdb", "tt0133093"), ("tvdb", "abc"))).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(Edit()).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new UpdateMediaMetadataCommand { Id = Guid.NewGuid(), LockedFields = [] }).ShouldNotHaveAnyValidationErrors();
    }

    [TestCase("tmdb")]
    [TestCase("themoviedb")]
    [TestCase("imdb")]
    public void ReidentifyMedia_ShouldRefuseTheId_WhenItIsKeptAsATmdbIdAndIsNotANumber(string provider)
    {
        var result = new ReidentifyMediaCommandValidator().TestValidate(Reidentify(provider, "tt0133093"));

        result.ShouldHaveValidationErrorFor(c => c.SelectedExternalId).WithErrorMessage(MediaExternalIdRules.TmdbIdNotNumberMessage);
    }

    [TestCase("tmdb", "603")]
    [TestCase("tvdb", "abc")]
    [TestCase("musicbrainz", "f27ec8db-af05-4f36-916e-3d57f91ecf5e")]
    public void ReidentifyMedia_ShouldAcceptTheId_WhenItFitsItsProvider(string provider, string value)
    {
        new ReidentifyMediaCommandValidator().TestValidate(Reidentify(provider, value)).ShouldNotHaveAnyValidationErrors();
    }
}
