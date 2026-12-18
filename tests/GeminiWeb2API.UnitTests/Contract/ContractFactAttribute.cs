using Xunit;

namespace GeminiWeb2API.UnitTests.Contract;

[AttributeUsage(AttributeTargets.Method)]
public sealed class ContractFactAttribute : FactAttribute
{
    public const string BinaryEnvironmentVariable = "GEMINI_WEB2API_CONTRACT_BINARY";

    public ContractFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BinaryEnvironmentVariable)))
        {
            Skip = $"Set {BinaryEnvironmentVariable} to the pinned v4.37.0 Windows binary to run runtime contract tests.";
        }
    }
}
