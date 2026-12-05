namespace Odyssey.OpenCli.Tests;

public sealed class ExitCodesTests
{
    [Test]
    public async Task Success_IsZero()
    {
        await Assert.That(ExitCodes.Success).IsEqualTo(0);
    }

    [Test]
    public async Task AllCodes_AreDistinct()
    {
        int[] codes =
        [
            ExitCodes.Success,
            ExitCodes.GeneralError,
            ExitCodes.InvalidUsage,
            ExitCodes.IoError,
            ExitCodes.NetworkError,
            ExitCodes.NotFound,
        ];

        await Assert.That(codes.Distinct().Count()).IsEqualTo(codes.Length);
    }

    [Test]
    public async Task AllCodes_StayWithinShellSafeRange()
    {
        int[] codes =
        [
            ExitCodes.Success,
            ExitCodes.GeneralError,
            ExitCodes.InvalidUsage,
            ExitCodes.IoError,
            ExitCodes.NetworkError,
            ExitCodes.NotFound,
        ];

        await Assert.That(codes.All(code => code is >= 0 and <= 125)).IsTrue();
    }

    [Test]
    [Arguments(ExitCodes.GeneralError, "general-error")]
    [Arguments(ExitCodes.InvalidUsage, "invalid-usage")]
    [Arguments(ExitCodes.IoError, "io-error")]
    [Arguments(ExitCodes.NetworkError, "network-error")]
    [Arguments(ExitCodes.NotFound, "not-found")]
    public async Task ErrorCode_NamesEachFailureCode(int exitCode, string expected)
    {
        await Assert.That(ExitCodes.ErrorCode(exitCode)).IsEqualTo(expected);
    }
}
