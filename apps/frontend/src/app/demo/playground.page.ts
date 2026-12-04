import { DatePipe } from "@angular/common";
import { Component, computed, inject, signal } from "@angular/core";
import { FormField, form } from "@angular/forms/signals";
import { RouterLink } from "@angular/router";
import { apiProblemMessage, type ApiResult } from "../api/api-error";
import {
  injectListEvents,
  injectGetEvent,
  type EventPage,
  type GetEventEndpointResponse,
} from "../api/generated/delivr";
import { DemoService, fictionalEvent, type DemoProblem } from "./demo.service";

@Component({
  selector: "app-playground-page",
  imports: [DatePipe, FormField, RouterLink],
  templateUrl: "./playground.page.html",
  styleUrl: "../events/events.css",
  host: { class: "block min-h-dvh bg-gray-100 text-gray-800 dark:bg-gray-900 dark:text-off-white" },
})
export class PlaygroundPage {
  protected readonly demo = inject(DemoService);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly selected = signal("");
  protected readonly model = signal({ mode: "200" });
  protected readonly simulator = form(this.model);
  protected readonly payload = JSON.stringify(fictionalEvent, null, 2);
  protected readonly curl = computed(
    () =>
      `curl '${location.origin}${this.demo.session()?.ingressPath ?? "/ingress/…"}' -H 'Content-Type: application/json' --data '${JSON.stringify(fictionalEvent)}'`,
  );
  protected readonly history = injectListEvents<EventPage, unknown>({ limit: 100 }, () => ({
    query: { enabled: !!this.demo.session(), retry: false },
  }));
  protected readonly detail = injectGetEvent<GetEventEndpointResponse, unknown>(
    () => this.selected(),
    () => ({
      query: { enabled: !!this.demo.session() && !!this.selected(), retry: false },
    }),
  );

  protected async begin(reset = false): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    const result = await this.demo.begin(reset);
    this.busy.set(false);
    if (this.showError(result)) return;
    this.selected.set("");
    this.model.set({ mode: this.demo.session()?.mode ?? "200" });
  }

  protected async setMode(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    const result = await this.demo.setMode(this.model().mode);
    this.busy.set(false);
    if (!this.showError(result))
      this.notice.set("Simulator updated. Future Attempts use this response.");
  }

  protected async send(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    const result = await this.demo.sendEvent();
    this.busy.set(false);
    if (result.ok) {
      this.selected.set(result.eventId);
      this.notice.set("Event durably accepted. Follow the Attempts below.");
    } else this.showError(result);
  }

  protected async copyCurl(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.curl());
      this.notice.set("curl command copied.");
    } catch {
      this.notice.set("Select and copy the curl command below.");
    }
  }

  private showError(result: ApiResult<DemoProblem>): boolean {
    if (result.ok) return false;
    const problem = result.problem;
    switch (problem.kind) {
      case "forbidden":
        this.error.set(
          "Open the playground directly in this browser, outside the private console.",
        );
        break;
      case "rate-limited":
        this.error.set(
          problem.message + (problem.retryAfter ? ` Retry-After: ${problem.retryAfter}.` : ""),
        );
        break;
      case "unauthorized":
        this.error.set("Your demo session expired. Start a new demo.");
        break;
      case "validation":
      case "network":
      case "problem":
      case "unexpected":
        this.error.set(apiProblemMessage(problem));
        break;
      default:
        problem satisfies never;
    }
    return true;
  }
}
