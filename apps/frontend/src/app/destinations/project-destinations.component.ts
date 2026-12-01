import { DOCUMENT } from "@angular/common";
import { HttpErrorResponse } from "@angular/common/http";
import { Component, inject, input, signal } from "@angular/core";
import { FormField, form, maxLength, required } from "@angular/forms/signals";
import { apiProblemMessage } from "../api/api-error";
import { injectListDestinations, type DestinationResponse } from "../api/generated/delivr";
import { DestinationService, type DestinationProblem } from "./destination.service";

@Component({
  selector: "app-project-destinations",
  imports: [FormField],
  templateUrl: "./project-destinations.component.html",
})
export class ProjectDestinationsComponent {
  private readonly document = inject(DOCUMENT);
  private readonly destinations = inject(DestinationService);

  readonly projectId = input.required<string>();
  readonly projectArchived = input.required<boolean>();

  protected readonly destinationsQuery = injectListDestinations<
    DestinationResponse[],
    HttpErrorResponse
  >(() => this.projectId(), { includeArchived: false }, { query: { retry: false } });
  protected readonly destinationModel = signal({ name: "", url: "" });
  protected readonly destinationForm = form(this.destinationModel, (path) => {
    required(path.name, { message: "Enter a destination name." });
    maxLength(path.name, 100, { message: "Use at most 100 characters." });
    required(path.url, { message: "Enter an HTTPS URL." });
    maxLength(path.url, 2048, { message: "Use at most 2048 characters." });
  });
  protected readonly editingDestinationId = signal<string | null>(null);
  protected readonly destinationNameError = signal<string | null>(null);
  protected readonly destinationUrlError = signal<string | null>(null);
  protected readonly createdSigningSecret = signal<string | null>(null);
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);

  protected startEditing(destination: DestinationResponse): void {
    this.destinationModel.set({ name: destination.name, url: destination.url });
    this.editingDestinationId.set(destination.id);
    this.clearErrors();
  }

  protected cancelForm(): void {
    this.destinationModel.set({ name: "", url: "" });
    this.editingDestinationId.set(null);
    this.clearErrors();
  }

  protected async save(): Promise<void> {
    this.destinationForm.name().markAsTouched();
    this.destinationForm.url().markAsTouched();
    if (this.destinationForm().invalid() || this.submitting()) return;
    this.submitting.set(true);
    this.clearErrors();
    const model = this.destinationModel();
    try {
      const destinationId = this.editingDestinationId();
      if (destinationId) {
        const result = await this.destinations.update(
          this.projectId(),
          destinationId,
          model.name,
          model.url,
        );
        if (!result.ok) return this.showProblem(result.problem);
      } else {
        const result = await this.destinations.create(this.projectId(), model.name, model.url);
        if (!result.ok) return this.showProblem(result.problem);
        this.createdSigningSecret.set(result.destination.signingSecret);
      }
      this.cancelForm();
    } finally {
      this.submitting.set(false);
    }
  }

  protected async archive(destination: DestinationResponse): Promise<void> {
    if (
      !this.document.defaultView?.confirm(
        "Archive this destination? It will no longer be available for new routes.",
      )
    )
      return;
    this.submitting.set(true);
    this.clearErrors();
    try {
      const result = await this.destinations.archive(this.projectId(), destination.id);
      if (!result.ok) this.showProblem(result.problem);
    } finally {
      this.submitting.set(false);
    }
  }

  protected async copySigningSecret(): Promise<void> {
    const secret = this.createdSigningSecret();
    if (secret) await this.document.defaultView?.navigator.clipboard.writeText(secret);
  }

  private clearErrors(): void {
    this.error.set(null);
    this.destinationNameError.set(null);
    this.destinationUrlError.set(null);
  }

  private showProblem(problem: DestinationProblem): void {
    if (problem.kind === "validation") {
      this.destinationNameError.set(problem.fields.name ?? null);
      this.destinationUrlError.set(problem.fields.url ?? null);
    } else this.error.set(apiProblemMessage(problem));
  }
}
