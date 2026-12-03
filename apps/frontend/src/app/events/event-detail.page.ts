import { DatePipe, KeyValuePipe } from "@angular/common";
import { Component, computed, inject, signal } from "@angular/core";
import { ActivatedRoute, RouterLink } from "@angular/router";
import { injectGetEvent, type EventDetailResponse } from "../api/generated/delivr";
import { ManagementHeaderComponent } from "../management/management-header.component";
import { EventService } from "./event.service";

@Component({
  selector: "app-event-detail-page",
  imports: [DatePipe, KeyValuePipe, RouterLink, ManagementHeaderComponent],
  templateUrl: "./event-detail.page.html",
  styleUrl: "./events.css",
  host: { class: "block min-h-dvh bg-gray-100 text-gray-800 dark:bg-gray-900 dark:text-off-white" },
})
export class EventDetailPage {
  protected readonly events = inject(EventService);
  private readonly route = inject(ActivatedRoute);
  protected readonly detail = injectGetEvent<EventDetailResponse, unknown>(
    this.route.snapshot.paramMap.get("eventId") ?? "",
    { query: { retry: false } },
  );
  protected readonly view = signal<"raw" | "json" | "base64">("raw");
  protected readonly body = computed(() => {
    const encoded = this.detail.data()?.bodyBase64;
    if (encoded === undefined) return { text: null, formatted: null };
    const bytes = Uint8Array.from(atob(encoded), (character) => character.charCodeAt(0));
    try {
      const text = new TextDecoder("utf-8", { fatal: true }).decode(bytes);
      let formatted: string | null = null;
      try {
        formatted = JSON.stringify(JSON.parse(text), null, 2);
      } catch {
        /* Not every Event is JSON. */
      }
      return { text, formatted };
    } catch {
      return { text: null, formatted: null };
    }
  });
  protected readonly displayedBody = computed(() =>
    this.view() === "base64"
      ? this.detail.data()?.bodyBase64
      : this.view() === "json"
        ? this.body().formatted
        : this.body().text,
  );
}
