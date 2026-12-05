using FluentAssertions;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Common;

namespace SOFIA.UnitTests.Sunat.Contracts;

public class SunatApiResponseTests
{
    [Theory]
    [InlineData(0, "Sunat.Api.Timeout", true)]
    [InlineData(401, "Auth.ApiKey.Invalid", true)]
    [InlineData(403, "Auth.Forbidden", true)]
    [InlineData(408, "Sunat.Api.ErrorHttp", true)]
    [InlineData(429, "Request.RateLimited", true)]
    [InlineData(500, "Server.Unexpected", true)]
    [InlineData(503, "Sunat.Api.ErrorHttp", true)]
    [InlineData(409, "Concurrency.Conflict", true)]
    [InlineData(409, "Document.Affected.NotAccepted", true)]
    [InlineData(422, "Document.Affected.NotFound", true)]
    [InlineData(422, "Tenant.Certificate.Unusable", true)]
    [InlineData(400, "Request.Validation", false)]
    [InlineData(409, "Document.ExternalId.Conflict", false)]
    [InlineData(409, "Document.Number.Duplicated", false)]
    [InlineData(422, "Document.Series.Exhausted", false)]
    [InlineData(404, "Document.NotFound", false)]
    public void IsTransient_Failure_FollowsTheRetryRules(int status, string code, bool expected) =>
        SunatApiResponse<SunatFile>.Failure(status, code, "m").IsTransient.Should().Be(expected);

    [Theory]
    [InlineData(0, 503, ErrorType.Failure)]
    [InlineData(400, 400, ErrorType.Validation)]
    [InlineData(401, 502, ErrorType.Failure)]
    [InlineData(403, 502, ErrorType.Failure)]
    [InlineData(404, 404, ErrorType.NotFound)]
    [InlineData(409, 409, ErrorType.Conflict)]
    [InlineData(422, 422, ErrorType.Validation)]
    [InlineData(429, 502, ErrorType.Failure)]
    [InlineData(500, 502, ErrorType.Failure)]
    public void Failure_ApiStatus_NeverAnswersAnAuthStatusToSofiaClients(int status, int callerStatus, ErrorType type)
    {
        var response = SunatApiResponse<SunatFile>.Failure(status, "A.B", "m");

        _ = response.Status.Should().Be(status);
        _ = response.Result.StatusCode.Should().Be(callerStatus);
        _ = response.Result.Error.Should().Be(new Error("A.B", "m", type));
        _ = response.Value.Should().BeNull();
        _ = response.OutcomeUnknown.Should().Be(status == 0);
    }

    [Fact]
    public void Success_Value_IsNeitherTransientNorUnknown()
    {
        var file = new SunatFile([1], "application/pdf", "a.pdf");

        var response = SunatApiResponse<SunatFile>.Success(200, file);

        _ = response.IsSuccess.Should().BeTrue();
        _ = response.Value.Should().Be(file);
        _ = response.IsTransient.Should().BeFalse();
        _ = response.OutcomeUnknown.Should().BeFalse();
    }
}
