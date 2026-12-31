namespace Ofa.Common.Time;

public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemUtcClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
