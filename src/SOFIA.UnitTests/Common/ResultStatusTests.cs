using FluentAssertions;
using Moq;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.UnitTests.Common;

public class ResultStatusTests
{
    public static TheoryData<Error, int> Errores => new()
    {
        { Error.Validation("X.Y", "z"), 400 },
        { Error.Failure("X.Y", "z"), 400 },
        { Error.NotFound("X.Y", "z"), 404 },
        { Error.Conflict("X.Y", "z"), 409 },
        { Error.Unauthorized("X.Y", "z"), 401 },
        { Error.Forbidden("X.Y", "z"), 403 },
    };

    [Theory]
    [MemberData(nameof(Errores))]
    public void Failure_WithoutStatus_UsesTheOneOfTheErrorType(Error error, int esperado) =>
        _ = Result.Failure(error).StatusCode.Should().Be(esperado);

    [Fact]
    public void Failure_WithStatus_KeepsIt() =>
        _ = Result.Failure<int>(Error.Conflict("X.Y", "z"), 422).StatusCode.Should().Be(422);

    [Fact]
    public void GetSucursalId_WithoutBranch_IsForbiddenRatherThanUnauthorized() =>
        _ = new Mock<ICurrentUser>().Object.GetSucursalId().StatusCode.Should().Be(403);
}
