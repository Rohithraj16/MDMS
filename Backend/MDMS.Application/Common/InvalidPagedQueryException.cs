namespace MDMS.Application.Common;

public sealed class InvalidPagedQueryException(string parameterName, string message) : Exception(message)
{
    public string ParameterName { get; } = parameterName;
}
