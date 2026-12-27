namespace Bakery.Application.Common;

public abstract class AppException : Exception
{
    protected AppException(string message) : base(message)
    {
    }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message) : base(message)
    {
    }
}

/// <summary>State conflict, e.g. duplicate record, insufficient stock, concurrent modification.</summary>
public sealed class ConflictException : AppException
{
    public ConflictException(string message) : base(message)
    {
    }
}

/// <summary>Request is well-formed but violates a business rule.</summary>
public sealed class BusinessRuleException : AppException
{
    public BusinessRuleException(string message) : base(message)
    {
    }
}

public sealed class AuthenticationFailedException : AppException
{
    public AuthenticationFailedException(string message) : base(message)
    {
    }
}

/// <summary>Field-level validation failure raised by services (as opposed to the request validators).</summary>
public sealed class RequestValidationException : AppException
{
    public RequestValidationException(IDictionary<string, string[]> errors) : base("One or more validation errors occurred.")
    {
        Errors = errors;
    }

    public RequestValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = new[] { message } })
    {
    }

    public IDictionary<string, string[]> Errors { get; }
}
