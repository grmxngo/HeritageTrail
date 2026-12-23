namespace HeritageTrail.Web.Models.ViewModels;

public record CoordinatorOption(string Id, string Name, string Email);
public record AttendanceRow(string Id, string Name, bool Present);
public record PhotoReview(string Id, int Step, string Caption);
public record ProgrammeDesk(Event Programme, List<AttendanceRow> Roster,
    List<CoordinatorOption> Coordinators, List<PhotoReview> Photos, DateTime Now);
