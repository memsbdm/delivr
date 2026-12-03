import { DatePipe } from "@angular/common";
import { Component, computed, inject, signal } from "@angular/core";
import { FormField, form } from "@angular/forms/signals";
import { ActivatedRoute, RouterLink } from "@angular/router";
import {
  injectListEvents,
  injectListProjects,
  injectListSources,
  injectListDestinations,
  type EventPageResponse,
  type ListEventsParams,
} from "../api/generated/delivr";
import { ManagementHeaderComponent } from "../management/management-header.component";
import { EventService } from "./event.service";

@Component({
  selector: "app-event-history-page",
  imports: [DatePipe, FormField, RouterLink, ManagementHeaderComponent],
  templateUrl: "./event-history.page.html",
  styleUrl: "./events.css",
  host: { class: "block min-h-dvh bg-gray-100 text-gray-800 dark:bg-gray-900 dark:text-off-white" },
})
export class EventHistoryPage {
  protected readonly events = inject(EventService);
  private readonly route = inject(ActivatedRoute);
  protected readonly model = signal({
    projectId: this.route.snapshot.queryParamMap.get("projectId") ?? "",
    sourceId: "",
    destinationId: "",
    status: "",
    from: "",
    until: "",
  });
  protected readonly filters = form(this.model);
  protected readonly projects = injectListProjects({ includeArchived: true });
  protected readonly sources = injectListSources(
    () => this.model().projectId,
    { includeArchived: true },
    () => ({ query: { enabled: !!this.model().projectId } }),
  );
  protected readonly destinations = injectListDestinations(
    () => this.model().projectId,
    { includeArchived: true },
    () => ({ query: { enabled: !!this.model().projectId } }),
  );
  private readonly applied = signal<ListEventsParams>({
    projectId: this.model().projectId || undefined,
  });
  protected readonly cursors = signal<(string | undefined)[]>([undefined]);
  private readonly params = computed(() => ({
    ...this.applied(),
    limit: 25,
    cursor: this.cursors().at(-1),
  }));
  protected readonly history = injectListEvents<EventPageResponse, unknown>(() => this.params(), {
    query: { retry: false },
  });

  protected projectChanged(): void {
    this.model.update((model) => ({ ...model, sourceId: "", destinationId: "" }));
  }

  protected apply(): void {
    const model = this.model();
    this.cursors.set([undefined]);
    this.applied.set({
      projectId: model.projectId || undefined,
      sourceId: model.sourceId || undefined,
      destinationId: model.destinationId || undefined,
      status: model.status || undefined,
      from: model.from ? `${model.from}Z` : undefined,
      until: model.until ? `${model.until}Z` : undefined,
    });
  }

  protected next(): void {
    const cursor = this.history.data()?.nextCursor;
    if (cursor) this.cursors.update((cursors) => [...cursors, cursor]);
  }

  protected previous(): void {
    this.cursors.update((cursors) => (cursors.length > 1 ? cursors.slice(0, -1) : cursors));
  }
}
