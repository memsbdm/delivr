namespace Delivr.Application.Features.Sources;

public sealed record SourceNotFound;
public sealed record SourceArchived;
public sealed record ProjectNotFound;
public sealed record InvalidOverlapHours(string Message);
public sealed record OrganizationAccessDenied;
