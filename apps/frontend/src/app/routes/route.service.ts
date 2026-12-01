import { HttpErrorResponse } from "@angular/common/http";
import { Service, inject } from "@angular/core";
import { QueryClient } from "@tanstack/angular-query";
import { toApiProblem, type ApiProblem } from "../api/api-error";
import {
  getListRoutesQueryKey,
  injectCreateRoute,
  injectRemoveRoute,
  type RouteResponse,
} from "../api/generated/delivr";

export type RouteResult =
  | { readonly ok: true; readonly route?: RouteResponse }
  | { readonly ok: false; readonly problem: ApiProblem };

@Service()
export class RouteService {
  private readonly queryClient = inject(QueryClient);
  private readonly createMutation = injectCreateRoute<HttpErrorResponse>();
  private readonly removeMutation = injectRemoveRoute<HttpErrorResponse>();

  async create(projectId: string, sourceId: string, destinationId: string): Promise<RouteResult> {
    try {
      const route = await this.createMutation.mutateAsync({
        projectId,
        data: { sourceId, destinationId },
      });
      await this.invalidate(projectId);
      return { ok: true, route };
    } catch (error) {
      return { ok: false, problem: toApiProblem(error) };
    }
  }

  async remove(projectId: string, routeId: string): Promise<RouteResult> {
    try {
      await this.removeMutation.mutateAsync({ projectId, routeId });
      await this.invalidate(projectId);
      return { ok: true };
    } catch (error) {
      return { ok: false, problem: toApiProblem(error) };
    }
  }

  private invalidate(projectId: string): Promise<void> {
    return this.queryClient.invalidateQueries({ queryKey: getListRoutesQueryKey(projectId) });
  }
}
