import { DatePipe, KeyValuePipe } from "@angular/common";
import { Component, computed, inject, signal } from "@angular/core";
import { ActivatedRoute, RouterLink } from "@angular/router";
import { apiProblemMessage } from "../api/api-error";
import { injectGetEvent, type GetEventEndpointResponse } from "../api/generated/delivr";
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
  protected readonly detail = injectGetEvent<GetEventEndpointResponse, unknown>(
    this.route.snapshot.paramMap.get("eventId") ?? "",
    { query: { retry: false } },
  );
  protected readonly replaying = signal<string | null>(null);
  protected readonly replayError = signal<string | null>(null);
  protected readonly replayNotice = signal<string | null>(null);

  protected async replay(deliveryId: string): Promise<void> {
    const eventId = this.detail.data()?.id;
    if (!eventId || this.replaying()) return;
    this.replaying.set(deliveryId);
    this.replayError.set(null);
    this.replayNotice.set(null);
    const result = await this.events.replay(eventId, deliveryId);
    this.replaying.set(null);
    if (result.ok) {
      this.replayNotice.set(
        "Replay created with its own eight-Attempt budget. The original history is unchanged.",
      );
    } else {
      switch (result.problem.kind) {
        case "network":
          this.replayError.set(
            "The Replay could not be confirmed. Refresh history before trying again.",
          );
          break;
        case "validation":
        case "unauthorized":
        case "problem":
        case "unexpected":
          this.replayError.set(apiProblemMessage(result.problem));
          break;
      }
    }
  }

  protected readonly view = signal<"raw" | "json" | "base64">("raw");
  protected readonly body = computed(() => {
    const encoded = this.detail.data()?.bodyBase64;
    if (encoded === undefined) return { text: null, formatted: null };
    const text = decodeUtf8(encoded);
    if (text === null) return { text: null, formatted: null };
    let formatted: string | null = null;
    try {
      formatted = formatJson(text);
    } catch {
      /* Not every Event is JSON. */
    }
    return { text, formatted };
  });
  protected readonly displayedBody = computed(() =>
    this.view() === "base64"
      ? this.detail.data()?.bodyBase64
      : this.view() === "json"
        ? this.body().formatted
        : this.body().text,
  );

  protected readonly deliveries = computed(() =>
    (this.detail.data()?.deliveries ?? []).map((delivery) => ({
      ...delivery,
      attempts: delivery.attempts.map((attempt) => {
        const text = decodeUtf8(attempt.responseExcerptBase64);
        return {
          ...attempt,
          excerpt: {
            label: text === null ? "Base64 (binary or incomplete UTF-8)" : "UTF-8",
            text: text ?? attempt.responseExcerptBase64,
          },
        };
      }),
    })),
  );
}

function decodeUtf8(encoded: string): string | null {
  const bytes = Uint8Array.from(atob(encoded), (character) => character.charCodeAt(0));
  try {
    return new TextDecoder("utf-8", { fatal: true }).decode(bytes);
  } catch {
    return null;
  }
}

function formatJson(text: string): string {
  // Validate syntax, but format the original tokens rather than rounded JavaScript numbers.
  JSON.parse(text);
  const tokens = text.match(/"(?:[^"\\]|\\.)*"|[^\s]/g) ?? [];
  let depth = 0;
  let output = "";
  const newline = () => `\n${"  ".repeat(depth)}`;
  for (let index = 0; index < tokens.length; index++) {
    const token = tokens[index];
    switch (token) {
      case "{":
      case "[":
        output += token;
        depth++;
        if (tokens[index + 1] !== "}" && tokens[index + 1] !== "]") output += newline();
        break;
      case "}":
      case "]":
        depth--;
        if (tokens[index - 1] !== "{" && tokens[index - 1] !== "[") output += newline();
        output += token;
        break;
      case ",":
        output += `,${newline()}`;
        break;
      case ":":
        output += ": ";
        break;
      default:
        output += token;
    }
  }
  return output;
}
