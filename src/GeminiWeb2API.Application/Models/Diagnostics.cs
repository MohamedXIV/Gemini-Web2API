namespace GeminiWeb2API.Application.Models;

public enum DiagnosticOutcome
{
    NotChecked,
    Passed,
    Warning,
    Failed
}

public enum DiagnosticFailureKind
{
    None,
    MissingCredentials,
    ServerStopped,
    PortConflict,
    ServerUnreachable,
    TimedOut,
    InvalidCredentials,
    AuthenticationDisabled,
    AdminApiUnavailable,
    UnsupportedVersion,
    MalformedResponse,
    RateLimited,
    UpstreamError,
    InvalidRequest,
    ConfirmationRequired,
    ServerError,
    UnexpectedHttpStatus
}

public sealed record DiagnosticCheck(
    DiagnosticOutcome Outcome,
    DiagnosticFailureKind FailureKind,
    string Summary,
    string NextStep,
    int? HttpStatusCode = null)
{
    public static DiagnosticCheck Passed(
        string summary,
        string nextStep = "No action is required.",
        int? httpStatusCode = 200) =>
        new(DiagnosticOutcome.Passed, DiagnosticFailureKind.None, summary, nextStep, httpStatusCode);

    public static DiagnosticCheck Warning(
        DiagnosticFailureKind failureKind,
        string summary,
        string nextStep,
        int? httpStatusCode = null) =>
        new(DiagnosticOutcome.Warning, failureKind, summary, nextStep, httpStatusCode);

    public static DiagnosticCheck Failed(
        DiagnosticFailureKind failureKind,
        string summary,
        string nextStep,
        int? httpStatusCode = null) =>
        new(DiagnosticOutcome.Failed, failureKind, summary, nextStep, httpStatusCode);

    public static DiagnosticCheck NotChecked(
        DiagnosticFailureKind failureKind,
        string summary,
        string nextStep,
        int? httpStatusCode = null) =>
        new(DiagnosticOutcome.NotChecked, failureKind, summary, nextStep, httpStatusCode);
}

public sealed record ApiResult<T>(T? Value, DiagnosticCheck Check)
    where T : class
{
    public bool IsSuccess =>
        Value is not null && Check.Outcome == DiagnosticOutcome.Passed;

    public static ApiResult<T> Success(T value, DiagnosticCheck? check = null) =>
        new(value, check ?? DiagnosticCheck.Passed("The request completed successfully."));

    public static ApiResult<T> Failure(DiagnosticCheck check) =>
        new(null, check);
}
