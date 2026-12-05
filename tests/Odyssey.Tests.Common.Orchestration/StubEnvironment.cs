namespace Odyssey.Tests.Common.Orchestration;

/// <summary>An environment lookup over fixed variables. Any name not listed reads as unset.</summary>
public static class StubEnvironment
{
    public static Func<string, string?> With(params (string Name, string? Value)[] variables) =>
        name => variables.FirstOrDefault(v => v.Name == name).Value;
}
