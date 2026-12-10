using System.Net;
using System.Text;
using K7.Shared.Extensions;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class HttpResponseMessageExtensionsTests
{
    private static HttpResponseMessage Answer(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/problem+json") };

    [Test]
    public async Task EnsureSuccessWithDetailsAsync_ShouldNameTheFieldsRefused_WhenTheServerAnswersAValidationProblem()
    {
        using var response = Answer(HttpStatusCode.BadRequest, """{"title":"One or more validation errors occurred.","errors":{"ExternalIds[0].Value":["A TMDb id is a positive number."]}}""");

        var act = () => response.EnsureSuccessWithDetailsAsync();

        var thrown = (await act.Should().ThrowAsync<K7ValidationException>()).Which;
        thrown.Message.Should().Be("A TMDb id is a positive number.");
        thrown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        thrown.Errors.Should().ContainKey("ExternalIds[0].Value");
    }

    [Test]
    public async Task EnsureSuccessWithDetailsAsync_ShouldGiveTheDetail_WhenTheProblemNamesNoField()
    {
        using var response = Answer(HttpStatusCode.UnprocessableEntity, """{"title":"Unprocessable","detail":"not-allowed"}""");

        var act = () => response.EnsureSuccessWithDetailsAsync();

        var thrown = (await act.Should().ThrowAsync<HttpRequestException>()).Which;
        thrown.Should().NotBeOfType<K7ValidationException>();
        thrown.Message.Should().Be("not-allowed");
    }
}
