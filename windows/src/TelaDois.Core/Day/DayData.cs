namespace TelaDois.Core.Day;

/// <summary>Um compromisso de hoje, como o Zênite manda.</summary>
public sealed record DayEvent(string Title, DateTimeOffset Start, DateTimeOffset? End, bool AllDay);

public sealed record DayTask(string Title, string Priority, string? DueOn);

/// <summary>O dia do Zênite: até quatro tarefas e o total de pendentes.</summary>
public sealed record DayData(string Date, IReadOnlyList<DayEvent> Events, IReadOnlyList<DayTask> Tasks, int TaskCount);

public enum DayKind { NotConnected, Loading, Ready, Stale }

public sealed record DaySnapshot(DayKind Kind, DayData? Data, DateTimeOffset? FetchedAt);
