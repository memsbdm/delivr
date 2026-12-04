import { HttpClient, HttpErrorResponse } from "@angular/common/http";
import { Service, computed, inject, signal } from "@angular/core";
import { QueryClient, injectMutation } from "@tanstack/angular-query";
import { firstValueFrom } from "rxjs";
import { apiProblemMessage, toApiProblem, type ApiProblem, type ApiResult } from "../api/api-error";
import {
  getGetDemoSessionQueryKey,
  injectGetDemoSession,
  injectStartDemoSession,
  injectResetDemoSession,
  injectSetSimulatorMode,
  getListEventsQueryKey,
  type DemoState,
  type IngestEventEndpointResponse,
} from "../api/generated/delivr";

export const fictionalEvent = {
  type: "payment.completed",
  paymentId: "pay_fictional_1042",
  amount: 4200,
  currency: "EUR",
};

export type DemoProblem =
  | ApiProblem
  | { kind: "forbidden" }
  | { kind: "rate-limited"; message: string; retryAfter: string | null };

function toDemoProblem(error: unknown): DemoProblem {
  const problem = toApiProblem(error);
  if (error instanceof HttpErrorResponse) {
    if (error.status === 403) return { kind: "forbidden" };
    if (error.status === 429)
      return {
        kind: "rate-limited",
        message: problem.kind === "problem" ? apiProblemMessage(problem) : "Demo limit reached.",
        retryAfter: error.headers.get("Retry-After"),
      };
  }
  return problem;
}

@Service()
export class DemoService {
  private readonly http = inject(HttpClient);
  private readonly queries = inject(QueryClient);
  private readonly active = signal(false);
  private readonly state = injectGetDemoSession<DemoState, unknown>(() => ({
    query: { enabled: this.active(), retry: false },
  }));
  private readonly start = injectStartDemoSession<unknown>();
  private readonly reset = injectResetDemoSession<unknown>();
  private readonly mode = injectSetSimulatorMode<unknown>();
  // Raw ingress accepts arbitrary bytes, not a management JSON DTO.
  private readonly send = injectMutation(() => ({
    mutationFn: (path: string) =>
      firstValueFrom(this.http.post<IngestEventEndpointResponse>(path, fictionalEvent)),
  }));
  readonly session = computed(() => this.state.data());

  async begin(reset = false): Promise<ApiResult<DemoProblem>> {
    try {
      const state = await (reset ? this.reset.mutateAsync() : this.start.mutateAsync());
      await this.queries.cancelQueries();
      this.queries.clear();
      this.queries.setQueryData(getGetDemoSessionQueryKey(), state);
      this.active.set(true);
      // Reattach the observer after clearing the previous Organization's cache.
      await this.state.refetch();
      return { ok: true };
    } catch (error) {
      return { ok: false, problem: toDemoProblem(error) };
    }
  }

  async setMode(mode: string): Promise<ApiResult<DemoProblem>> {
    try {
      await this.mode.mutateAsync({ data: { mode } });
      await this.state.refetch();
      return { ok: true };
    } catch (error) {
      return { ok: false, problem: toDemoProblem(error) };
    }
  }

  async sendEvent(): Promise<
    { ok: true; eventId: string } | Exclude<ApiResult<DemoProblem>, { ok: true }>
  > {
    try {
      const session = this.session();
      if (!session) return { ok: false, problem: { kind: "unauthorized" } };
      const accepted = await this.send.mutateAsync(session.ingressPath);
      await this.state.refetch();
      await this.queries.invalidateQueries({ queryKey: getListEventsQueryKey() });
      return { ok: true, eventId: accepted.eventId };
    } catch (error) {
      return { ok: false, problem: toDemoProblem(error) };
    }
  }

  errorMessage(error: unknown): string {
    return apiProblemMessage(toApiProblem(error));
  }
}
