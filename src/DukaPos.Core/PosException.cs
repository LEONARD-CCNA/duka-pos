namespace DukaPos.Core;

/// <summary>Something the person at the till asked for that can't be done. The message is written for them.</summary>
public sealed class PosException : Exception
{
    public PosException()
    {
    }

    public PosException(string message)
        : base(message)
    {
    }

    public PosException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
