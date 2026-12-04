import { DecimalPipe, PercentPipe } from "@angular/common";
import { Component, inject, signal } from "@angular/core";
import { FormField, form } from "@angular/forms/signals";
import {
  injectGetEventStatistics,
  injectListProjects,
  injectListSources,
  injectListDestinations,
  type EventStatistics,
  type GetEventStatisticsParams,
} from "../api/generated/delivr";
import { ManagementHeaderComponent } from "../management/management-header.component";
import { EventService } from "./event.service";

@Component({
  selector: "app-statistics-page",
  imports: [DecimalPipe, PercentPipe, FormField, ManagementHeaderComponent],
  templateUrl: "./statistics.page.html",
  styleUrl: "./events.css",
  host: { class: "block min-h-dvh bg-gray-100 text-gray-800 dark:bg-gray-900 dark:text-off-white" },
})
export class StatisticsPage {
  protected readonly events = inject(EventService);
  protected readonly model = signal({
    projectId: "",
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
  private readonly applied = signal<GetEventStatisticsParams>({});
  protected readonly statistics = injectGetEventStatistics<EventStatistics, unknown>(
    () => this.applied(),
    {
      query: { retry: false },
    },
  );

  protected projectChanged(): void {
    this.model.update((model) => ({ ...model, sourceId: "", destinationId: "" }));
  }

  protected apply(): void {
    const model = this.model();
    this.applied.set({
      projectId: model.projectId || undefined,
      sourceId: model.sourceId || undefined,
      destinationId: model.destinationId || undefined,
      status: model.status || undefined,
      from: model.from ? `${model.from}Z` : undefined,
      until: model.until ? `${model.until}Z` : undefined,
    });
  }
}
