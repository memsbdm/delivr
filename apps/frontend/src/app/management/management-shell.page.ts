import { HttpErrorResponse } from "@angular/common/http";
import { DatePipe } from "@angular/common";
import { Component, inject, signal } from "@angular/core";
import { FormField, form, maxLength, required } from "@angular/forms/signals";
import { Router, RouterLink } from "@angular/router";
import { apiProblemMessage, toApiProblem } from "../api/api-error";
import { injectListProjects, type ProjectResponse } from "../api/generated/delivr";
import { ProjectService, type ProjectProblem } from "../projects/project.service";
import { ManagementHeaderComponent } from "./management-header.component";

@Component({
  selector: "app-management-shell-page",
  imports: [DatePipe, FormField, RouterLink, ManagementHeaderComponent],
  templateUrl: "./management-shell.page.html",
  host: { class: "block min-h-dvh bg-gray-100 text-gray-800 dark:bg-gray-900 dark:text-off-white" },
})
export class ManagementShellPage {
  private readonly projects = inject(ProjectService);
  private readonly router = inject(Router);
  protected readonly includeArchived = signal(false);
  protected readonly projectsQuery = injectListProjects<ProjectResponse[], HttpErrorResponse>(
    () => ({ includeArchived: this.includeArchived() }),
    { query: { retry: false } },
  );
  protected readonly createModel = signal({ name: "" });
  protected readonly createForm = form(this.createModel, (path) => {
    required(path.name, { message: "Enter a project name." });
    maxLength(path.name, 100, { message: "Use at most 100 characters." });
  });
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly nameError = signal<string | null>(null);

  protected async create(): Promise<void> {
    this.createForm.name().markAsTouched();
    if (this.createForm().invalid() || this.submitting()) return;
    this.submitting.set(true);
    this.error.set(null);
    this.nameError.set(null);
    try {
      const result = await this.projects.create(this.createModel().name);
      if (!result.ok) {
        this.showProblem(result.problem);
        return;
      }
      this.createModel.set({ name: "" });
      await this.router.navigate(["/projects", result.project.id]);
    } finally {
      this.submitting.set(false);
    }
  }

  protected projectStatus(project: ProjectResponse): string {
    return project.isArchived ? "Archived" : "Active";
  }

  protected queryError(): string {
    return apiProblemMessage(toApiProblem(this.projectsQuery.error()));
  }

  private showProblem(problem: ProjectProblem): void {
    if (problem.kind === "validation") {
      this.nameError.set(problem.fields.name ?? "The project name is invalid.");
    } else {
      this.error.set(apiProblemMessage(problem));
    }
  }
}
