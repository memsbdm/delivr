import { HttpErrorResponse } from "@angular/common/http";
import { Service, inject } from "@angular/core";
import { QueryClient } from "@tanstack/angular-query";
import { toApiProblem, type ApiProblem } from "../api/api-error";
import {
  getListDestinationsQueryKey,
  injectArchiveDestination,
  injectCreateDestination,
  injectUpdateDestination,
  type CreateDestinationEndpointResponse,
  type DestinationResponse,
} from "../api/generated/delivr";

export interface DestinationValidation {
  readonly name?: string;
  readonly url?: string;
}
export type DestinationProblem =
  | { readonly kind: "validation"; readonly fields: DestinationValidation }
  | Exclude<ApiProblem, { readonly kind: "validation" }>;
export type DestinationResult =
  | { readonly ok: true; readonly destination: DestinationResponse }
  | { readonly ok: false; readonly problem: DestinationProblem };
export type CreatedDestinationResult =
  | { readonly ok: true; readonly destination: CreateDestinationEndpointResponse }
  | { readonly ok: false; readonly problem: DestinationProblem };

@Service()
export class DestinationService {
  private readonly queryClient = inject(QueryClient);
  private readonly createMutation = injectCreateDestination<HttpErrorResponse>();
  private readonly updateMutation = injectUpdateDestination<HttpErrorResponse>();
  private readonly archiveMutation = injectArchiveDestination<HttpErrorResponse>();

  async create(projectId: string, name: string, url: string): Promise<CreatedDestinationResult> {
    try {
      const destination = await this.createMutation.mutateAsync({
        projectId,
        data: { name, url },
      });
      await this.invalidate(projectId);
      return { ok: true, destination };
    } catch (error) {
      return { ok: false, problem: this.normalize(error) };
    }
  }

  async update(
    projectId: string,
    destinationId: string,
    name: string,
    url: string,
  ): Promise<DestinationResult> {
    try {
      const destination = await this.updateMutation.mutateAsync({
        projectId,
        destinationId,
        data: { name, url },
      });
      await this.invalidate(projectId);
      return { ok: true, destination };
    } catch (error) {
      return { ok: false, problem: this.normalize(error) };
    }
  }

  async archive(projectId: string, destinationId: string): Promise<DestinationResult> {
    try {
      const destination = await this.archiveMutation.mutateAsync({ projectId, destinationId });
      await this.invalidate(projectId);
      return { ok: true, destination };
    } catch (error) {
      return { ok: false, problem: this.normalize(error) };
    }
  }

  private invalidate(projectId: string): Promise<void> {
    return this.queryClient.invalidateQueries({
      queryKey: getListDestinationsQueryKey(projectId),
    });
  }

  private normalize(error: unknown): DestinationProblem {
    const problem = toApiProblem(error);
    return problem.kind === "validation"
      ? {
          kind: "validation",
          fields: {
            name: problem.fields["name"]?.at(0),
            url: problem.fields["url"]?.at(0),
          },
        }
      : problem;
  }
}
