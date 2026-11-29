import { HttpErrorResponse } from "@angular/common/http";
import { Service, inject } from "@angular/core";
import { QueryClient } from "@tanstack/angular-query";
import { toApiProblem, type ApiProblem } from "../api/api-error";
import {
  getListSourcesQueryKey,
  injectArchiveSource,
  injectCreateSource,
  injectRotateSourceRoutingKey,
  injectSetSourceEnabled,
  type SourceResponse,
} from "../api/generated/delivr";

export type SourceProblem = ApiProblem;
export type SourceResult =
  | { readonly ok: true; readonly source: SourceResponse }
  | { readonly ok: false; readonly problem: SourceProblem };

@Service()
export class SourceService {
  private readonly queryClient = inject(QueryClient);
  private readonly createMutation = injectCreateSource<HttpErrorResponse>();
  private readonly enabledMutation = injectSetSourceEnabled<HttpErrorResponse>();
  private readonly archiveMutation = injectArchiveSource<HttpErrorResponse>();
  private readonly rotateMutation = injectRotateSourceRoutingKey<HttpErrorResponse>();

  create(projectId: string, name: string): Promise<SourceResult> {
    return this.execute(projectId, () =>
      this.createMutation.mutateAsync({ projectId, data: { name } }),
    );
  }

  setEnabled(projectId: string, sourceId: string, enabled: boolean): Promise<SourceResult> {
    return this.execute(projectId, () =>
      this.enabledMutation.mutateAsync({ projectId, sourceId, data: { enabled } }),
    );
  }

  archive(projectId: string, sourceId: string): Promise<SourceResult> {
    return this.execute(projectId, () => this.archiveMutation.mutateAsync({ projectId, sourceId }));
  }

  rotate(projectId: string, sourceId: string, overlapHours: number | null): Promise<SourceResult> {
    return this.execute(projectId, () =>
      this.rotateMutation.mutateAsync({ projectId, sourceId, data: { overlapHours } }),
    );
  }

  private async execute(
    projectId: string,
    operation: () => Promise<SourceResponse>,
  ): Promise<SourceResult> {
    try {
      const source = await operation();
      await this.queryClient.invalidateQueries({ queryKey: getListSourcesQueryKey(projectId) });
      return { ok: true, source };
    } catch (error) {
      return { ok: false, problem: toApiProblem(error) };
    }
  }
}
