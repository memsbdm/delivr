namespace Delivr.Application.Features.Events;

public sealed record SourceNotFound;
public sealed record InvalidEvent(string Message);
public sealed record EventNotFound;
public sealed record OrganizationAccessDenied;
public sealed record InvalidHistoryFilter(string Message);
