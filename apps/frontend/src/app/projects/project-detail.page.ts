import { DatePipe, DOCUMENT } from "@angular/common";
import { HttpErrorResponse } from "@angular/common/http";
import { Component, inject, signal } from "@angular/core";
import { FormField, form, maxLength, required } from "@angular/forms/signals";
import { ActivatedRoute, Router, RouterLink } from "@angular/router";
import { apiProblemMessage, toApiProblem } from "../api/api-error";
import {
  injectGetProject,
  injectListSources,
  type ProjectResponse,
  type SourceResponse,
} from "../api/generated/delivr";
import { ProjectDestinationsComponent } from "../destinations/project-destinations.component";
import { ManagementHeaderComponent } from "../management/management-header.component";
import { ProjectService, type ProjectProblem } from "./project.service";
import { SourceService } from "../sources/source.service";
import { ProjectRoutesComponent } from "../routes/project-routes.component";

@Component({
  selector: "app-project-detail-page",
  imports: [
    DatePipe,
    FormField,
    RouterLink,
    ManagementHeaderComponent,
    ProjectDestinationsComponent,
    ProjectRoutesComponent,
  ],
  templateUrl: "./project-detail.page.html",
  host: { class: "block min-h-dvh bg-gray-100 text-gray-800 dark:bg-gray-900 dark:text-off-white" },
})
export class ProjectDetailPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly projects = inject(ProjectService);
  private readonly sources = inject(SourceService);
  protected readonly projectId = this.route.snapshot.paramMap.get("projectId") ?? "";
  protected readonly projectQuery = injectGetProject<ProjectResponse, HttpErrorResponse>(
    this.projectId,
    { query: { retry: false } },
  );
  protected readonly sourcesQuery = injectListSources<SourceResponse[], HttpErrorResponse>(
    this.projectId,
    { includeArchived: false },
    { query: { retry: false } },
  );
  protected readonly sourceModel = signal({ name: "" });
  protected readonly sourceForm = form(this.sourceModel, (path) => {
    required(path.name, { message: "Enter a source name." });
    maxLength(path.name, 100, { message: "Use at most 100 characters." });
  });
  protected readonly renameModel = signal({ name: "" });
  protected readonly renameForm = form(this.renameModel, (path) => {
    required(path.name, { message: "Enter a project name." });
    maxLength(path.name, 100, { message: "Use at most 100 characters." });
  });
  protected readonly editing = signal(false);
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly nameError = signal<string | null>(null);

  protected async createSource(): Promise<void> {
    this.sourceForm.name().markAsTouched();
    if (this.sourceForm().invalid() || this.submitting()) return;
    await this.runSourceAction(() => this.sources.create(this.projectId, this.sourceModel().name));
    if (!this.error()) this.sourceModel.set({ name: "" });
  }

  protected async toggleSource(source: SourceResponse): Promise<void> {
    await this.runSourceAction(() =>
      this.sources.setEnabled(this.projectId, source.id, !source.isEnabled),
    );
  }

  protected async rotateSource(source: SourceResponse, immediate: boolean): Promise<void> {
    const message = immediate
      ? "Rotate now and revoke the current URL immediately?"
      : "Rotate now and keep the current URL valid for 24 hours?";
    if (!this.document.defaultView?.confirm(message)) return;
    await this.runSourceAction(() =>
      this.sources.rotate(this.projectId, source.id, immediate ? null : 24),
    );
  }

  protected async archiveSource(source: SourceResponse): Promise<void> {
    if (
      !this.document.defaultView?.confirm(
        "Archive this source? It will stop accepting events immediately.",
      )
    )
      return;
    await this.runSourceAction(() => this.sources.archive(this.projectId, source.id));
  }

  protected async copyUrl(url: string): Promise<void> {
    await this.document.defaultView?.navigator.clipboard.writeText(url);
  }

  private async runSourceAction(
    operation: () => ReturnType<SourceService["create"]>,
  ): Promise<void> {
    this.submitting.set(true);
    this.error.set(null);
    try {
      const result = await operation();
      if (!result.ok) this.error.set(apiProblemMessage(result.problem));
    } finally {
      this.submitting.set(false);
    }
  }

  protected startEditing(): void {
    const project = this.projectQuery.data();
    if (!project) return;
    this.renameModel.set({ name: project.name });
    this.editing.set(true);
  }

  protected async rename(): Promise<void> {
    this.renameForm.name().markAsTouched();
    if (this.renameForm().invalid() || this.submitting()) return;
    this.submitting.set(true);
    this.clearErrors();
    try {
      const result = await this.projects.rename(this.projectId, this.renameModel().name);
      if (!result.ok) return this.showProblem(result.problem);
      this.editing.set(false);
    } finally {
      this.submitting.set(false);
    }
  }

  protected async archive(): Promise<void> {
    const confirmed = this.document.defaultView?.confirm(
      "Archive this project? It will leave active views, remain available for history, and cannot be restored in this version.",
    );
    if (!confirmed) return;
    this.submitting.set(true);
    this.clearErrors();
    try {
      const result = await this.projects.archive(this.projectId);
      if (!result.ok) return this.showProblem(result.problem);
      await this.projectQuery.refetch();
    } finally {
      this.submitting.set(false);
    }
  }

  protected queryError(): string {
    const error = this.projectQuery.error();
    if (error instanceof HttpErrorResponse && error.status === 404)
      return "This project does not exist or belongs to another organization.";
    return apiProblemMessage(toApiProblem(error));
  }

  private clearErrors(): void {
    this.error.set(null);
    this.nameError.set(null);
  }

  private showProblem(problem: ProjectProblem): void {
    if (problem.kind === "validation")
      this.nameError.set(problem.fields.name ?? "The project name is invalid.");
    else this.error.set(apiProblemMessage(problem));
  }
}
