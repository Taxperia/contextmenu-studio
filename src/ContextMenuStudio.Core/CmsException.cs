using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Core;

/// <summary>Base exception for expected, user presentable failures. Unexpected exceptions are logged and rethrown.</summary>
public class CmsException : Exception
{
    public ResultErrorCode ErrorCode { get; }

    public CmsException(ResultErrorCode code, string message, Exception? inner = null)
        : base(message, inner)
    {
        ErrorCode = code;
    }
}

/// <summary>Thrown by IRegistryStore implementations on any registry access failure.</summary>
public sealed class RegistryOperationException : CmsException
{
    public RegistryPath? Path { get; }

    public RegistryOperationException(ResultErrorCode code, string message, RegistryPath? path = null, Exception? inner = null)
        : base(code, message, inner)
    {
        Path = path;
    }
}
