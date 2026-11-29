using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Features.Projects;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Application.Projects;

public sealed class ArchiveProjectHandlerTests
{
  private static readonly DateTimeOffset ArchiveTime = new(2026, 11, 29, 14, 0, 0, TimeSpan.Zero);

  [Fact]
  public async Task HandleReturnsAnAlreadyArchivedProjectWithoutWritingAgain()
  {
    var organizationId = Guid.CreateVersion7();
    var project = new Project(organizationId, CreateName("Payments"));
    var originalArchiveTime = ArchiveTime.AddHours(-1);
    project.Archive(originalArchiveTime);
    var repository = new FakeProjectRepository(project);
    var handler = new ArchiveProjectHandler(
        new FakeCurrentOrganization(organizationId),
        repository,
        new FixedTimeProvider(ArchiveTime));

    var result = await handler.Handle(project.Id, CancellationToken.None);

    Assert.Same(project, result.Value);
    Assert.Equal(originalArchiveTime, project.ArchivedAt);
    Assert.Equal(0, repository.UpdateCount);
  }

  private static ProjectName CreateName(string value) =>
      Assert.IsType<ProjectName>(ProjectName.Create(value).Value);

  private sealed class FakeCurrentOrganization(Guid organizationId) : ICurrentOrganization
  {
    public Task<Guid?> GetOrganizationId(CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(organizationId);
  }

  private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => utcNow;
  }

  private sealed class FakeProjectRepository(Project project) : IProjectRepository
  {
    public int UpdateCount { get; private set; }

    public Task<Project?> GetById(Guid organizationId, Guid projectId, CancellationToken cancellationToken) =>
        Task.FromResult<Project?>(
            project.OrganizationId == organizationId && project.Id == projectId ? project : null);

    public Task Update(Project updatedProject, CancellationToken cancellationToken)
    {
      UpdateCount++;
      return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Project>> List(Guid organizationId, bool includeArchived, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<bool> TryCreate(Project newProject, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<bool> TryUpdate(Project updatedProject, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
  }
}
