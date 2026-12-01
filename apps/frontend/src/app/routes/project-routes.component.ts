import { DOCUMENT } from "@angular/common";
import { Component, computed, inject, input, signal } from "@angular/core";
import {
  injectListDestinations,
  injectListRoutes,
  injectListSources,
  type DestinationResponse,
  type RouteResponse,
  type SourceResponse,
} from "../api/generated/delivr";
import { apiProblemMessage } from "../api/api-error";
import { RouteService } from "./route.service";

@Component({
  selector: "app-project-routes",
  templateUrl: "./project-routes.component.html",
})
export class ProjectRoutesComponent {
  private readonly document = inject(DOCUMENT);
  private readonly routeService = inject(RouteService);
  readonly projectId = input.required<string>();
  readonly projectArchived = input.required<boolean>();
  protected readonly routesQuery = injectListRoutes<RouteResponse[], unknown>(
    () => this.projectId(),
    { query: { retry: false } },
  );
  protected readonly sourcesQuery = injectListSources<SourceResponse[], unknown>(
    () => this.projectId(),
    { includeArchived: false },
    { query: { retry: false } },
  );
  protected readonly destinationsQuery = injectListDestinations<DestinationResponse[], unknown>(
    () => this.projectId(),
    { includeArchived: false },
    { query: { retry: false } },
  );
  protected readonly sourceId = signal("");
  protected readonly destinationId = signal("");
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly canCreate = computed(
    () => !!this.sourceId() && !!this.destinationId() && !this.submitting(),
  );

  protected sourceName(id: string): string {
    return this.sourcesQuery.data()?.find((source) => source.id === id)?.name ?? "Archived source";
  }

  protected destinationName(id: string): string {
    return (
      this.destinationsQuery.data()?.find((destination) => destination.id === id)?.name ??
      "Archived destination"
    );
  }

  protected selectSource(event: Event): void {
    if (event.target instanceof HTMLSelectElement) this.sourceId.set(event.target.value);
  }

  protected selectDestination(event: Event): void {
    if (event.target instanceof HTMLSelectElement) this.destinationId.set(event.target.value);
  }

  protected async create(): Promise<void> {
    if (!this.canCreate()) return;
    await this.run(() =>
      this.routeService.create(this.projectId(), this.sourceId(), this.destinationId()),
    );
  }

  protected async remove(route: RouteResponse): Promise<void> {
    if (
      !this.document.defaultView?.confirm(
        "Remove this route? Future events will no longer fan out to this destination.",
      )
    )
      return;
    await this.run(() => this.routeService.remove(this.projectId(), route.id));
  }

  private async run(operation: () => ReturnType<RouteService["create"]>): Promise<void> {
    this.submitting.set(true);
    this.error.set(null);
    try {
      const result = await operation();
      if (!result.ok) this.error.set(apiProblemMessage(result.problem));
    } finally {
      this.submitting.set(false);
    }
  }
}
