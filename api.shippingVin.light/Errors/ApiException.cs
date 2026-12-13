namespace api.shippingVin.light.Errors;

/// <summary>
/// Erreur métier prévue, traduite en réponse ProblemDetails par <see cref="GlobalExceptionHandler"/>.
/// Le message est montré au client : il doit être compréhensible et ne rien révéler d'interne.
/// </summary>
public class ApiException(int statusCode, string message, string? code = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    /// <summary>Code stable exploitable par les applications (ex. « invalid_credentials »).</summary>
    public string? Code { get; } = code;

    public static ApiException BadRequest(string message, string? code = null) => new(StatusCodes.Status400BadRequest, message, code);
    public static ApiException Unauthorized(string message, string? code = null) => new(StatusCodes.Status401Unauthorized, message, code);
    public static ApiException Forbidden(string message, string? code = null) => new(StatusCodes.Status403Forbidden, message, code);
    public static ApiException NotFound(string message, string? code = null) => new(StatusCodes.Status404NotFound, message, code);
    public static ApiException Conflict(string message, string? code = null) => new(StatusCodes.Status409Conflict, message, code);
}
