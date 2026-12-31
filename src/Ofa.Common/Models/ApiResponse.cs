namespace Ofa.Common.Models;

public sealed class ApiResponse<T>
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public T? Data { get; init; }
    public string? ErrorCode { get; init; }
    public IReadOnlyDictionary<string, string[]>? ValidationErrors { get; init; }

    public static ApiResponse<T> Ok(T data, string message = "Success") => new()
    {
        Success = true,
        Message = message,
        Data = data
    };

    public static ApiResponse<T> Fail(string message, string errorCode = ErrorCodes.ValidationFailed,
        IReadOnlyDictionary<string, string[]>? errors = null) => new()
    {
        Success = false,
        Message = message,
        ErrorCode = errorCode,
        ValidationErrors = errors
    };
}

public sealed class PagedRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Search { get; set; }
    public string? SortBy { get; set; }
    public bool SortDescending { get; set; }

    public int ClampedPage => Page < 1 ? 1 : Page;
    public int ClampedPageSize => PageSize switch
    {
        < 1 => 25,
        > 200 => 200,
        _ => PageSize
    };
}

public sealed class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string Conflict = "CONFLICT";
    public const string DuplicateCode = "DUPLICATE_CODE";
    public const string ModuleNotEntitled = "MODULE_NOT_ENTITLED";
    public const string FeatureNotEntitled = "FEATURE_NOT_ENTITLED";
    public const string LimitReached = "TENANT_LIMIT_REACHED";
    public const string SettingLocked = "SETTING_LOCKED";
    public const string UnexpectedError = "UNEXPECTED_ERROR";
}
