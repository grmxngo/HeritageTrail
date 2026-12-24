namespace HeritageTrail.Web.Models.ViewModels;

public record CoordinatorOption(string Id, string Name, string Email);
public record AttendanceRow(string Id, string Name, bool Present, bool Locked, bool New);
public record WithdrawnRow(string Name, DateTime At, bool New);

/// <summary>A programme on the coordinator's list: what is new since they last opened it, or who has taken it over.</summary>
public record AssignedProgramme(Event Programme, string? News, string? NowWith);
public record ProgrammeDesk(Event Programme, List<AttendanceRow> Roster,
    List<CoordinatorOption> Coordinators, DateTime Now, List<WithdrawnRow> Withdrawn, DateTime? Seen);
