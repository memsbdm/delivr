import { HttpErrorResponse } from "@angular/common/http";
import { Service, inject } from "@angular/core";
import { QueryClient } from "@tanstack/angular-query";
import { toApiProblem, type ApiProblem } from "../api/api-error";
import {
  getGetProjectQueryKey,
  injectArchiveProject,
  injectCreateProject,
  injectRenameProject,
  type ProjectResponse,
} from "../api/generated/delivr";

export interface ProjectValidation {
  readonly name?: string;
}
export type ProjectProblem =
  | { readonly kind: "validation"; readonly fields: ProjectValidation }
  | Exclude<ApiProblem, { readonly kind: "validation" }>;
export type ProjectResult =
  | { readonly ok: true; readonly project: ProjectResponse }
  | { readonly ok: false; readonly problem: ProjectProblem };

@Service()
export class ProjectService {
  private readonly queryClient = inject(QueryClient);
  private readonly createMutation = injectCreateProject<HttpErrorResponse>();
  private readonly renameMutation = injectRenameProject<HttpErrorResponse>();
  private readonly archiveMutation = injectArchiveProject<HttpErrorResponse>();

  async create(name: string): Promise<ProjectResult> {
    return this.execute(() => this.createMutation.mutateAsync({ data: { name } }));
  }

  async rename(projectId: string, name: string): Promise<ProjectResult> {
    return this.execute(() => this.renameMutation.mutateAsync({ projectId, data: { name } }));
  }

  async archive(projectId: string): Promise<ProjectResult> {
    return this.execute(() => this.archiveMutation.mutateAsync({ projectId }));
  }

  private async execute(operation: () => Promise<ProjectResponse>): Promise<ProjectResult> {
    try {
      const project = await operation();
      await this.queryClient.invalidateQueries({ queryKey: ["/api/projects"] });
      await this.queryClient.invalidateQueries({ queryKey: getGetProjectQueryKey(project.id) });
      return { ok: true, project };
    } catch (error) {
      const problem = toApiProblem(error);
      return problem.kind === "validation"
        ? {
            ok: false,
            problem: { kind: "validation", fields: { name: problem.fields["name"]?.at(0) } },
          }
        : { ok: false, problem };
    }
  }
}
