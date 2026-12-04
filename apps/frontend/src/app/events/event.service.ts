import { Service, inject } from "@angular/core";
import { QueryClient } from "@tanstack/angular-query";
import { apiProblemMessage, toApiProblem, type ApiResult } from "../api/api-error";
import {
  getGetEventQueryKey,
  getListEventsQueryKey,
  injectReplayDelivery,
} from "../api/generated/delivr";

@Service()
export class EventService {
  private readonly queryClient = inject(QueryClient);
  private readonly replayMutation = injectReplayDelivery<unknown>();

  async replay(eventId: string, deliveryId: string): Promise<ApiResult> {
    try {
      await this.replayMutation.mutateAsync({ eventId, deliveryId });
      await Promise.all([
        this.queryClient.invalidateQueries({ queryKey: getGetEventQueryKey(eventId) }),
        this.queryClient.invalidateQueries({ queryKey: getListEventsQueryKey() }),
      ]);
      return { ok: true };
    } catch (error) {
      return { ok: false, problem: toApiProblem(error) };
    }
  }

  errorMessage(error: unknown): string {
    const problem = toApiProblem(error);
    if (problem.kind === "problem" && problem.status === 404)
      return "This event does not exist or belongs to another organization.";
    if (problem.kind === "validation")
      return problem.fields["filter"]?.[0] ?? "Check the history filters and try again.";
    return apiProblemMessage(problem);
  }
}
