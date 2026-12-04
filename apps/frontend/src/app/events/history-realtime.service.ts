import { Service, computed, effect, inject } from "@angular/core";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { QueryClient, type QueryFilters } from "@tanstack/angular-query";
import {
  getGetEventQueryKey,
  getListEventsQueryKey,
  getGetEventStatisticsQueryKey,
} from "../api/generated/delivr";
import { AuthService } from "../auth/auth.service";
import { DemoService } from "../demo/demo.service";
import { getGetDemoSessionQueryKey } from "../api/generated/delivr";

@Service()
export class HistoryRealtimeService {
  private readonly auth = inject(AuthService);
  private readonly demo = inject(DemoService);
  private readonly queries = inject(QueryClient);
  private readonly identity = computed(
    () => this.auth.user()?.id ?? this.demo.session()?.sessionId,
  );

  constructor() {
    effect((onCleanup) => {
      if (!this.identity()) return;
      const connection = new HubConnectionBuilder()
        .withUrl("/api/realtime")
        .configureLogging(LogLevel.None)
        .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 5000 })
        .build();
      let active = true;
      let retry: ReturnType<typeof setTimeout> | undefined;

      const scheduleRestart = () => {
        clearTimeout(retry);
        if (active) retry = setTimeout(() => void start(), 5000);
      };
      const resynchronize = async () => {
        await connection.invoke("Subscribe");
        if (active) await this.invalidate();
      };
      const start = async () => {
        try {
          await connection.start();
          if (!active) {
            await connection.stop();
            return;
          }
          await resynchronize();
        } catch {
          // Automatic reconnect does not cover initial start or a failed subscription.
          await connection.stop();
          scheduleRestart();
        }
      };
      connection.on("HistoryChanged", (hint: unknown) => {
        if (!active) return;
        const eventId =
          typeof hint === "object" &&
          hint !== null &&
          "eventId" in hint &&
          typeof hint.eventId === "string"
            ? hint.eventId
            : undefined;
        void this.invalidate(eventId);
      });
      connection.on("Resynchronize", () => {
        if (active) void this.invalidate();
      });
      connection.onreconnected(async () => {
        try {
          await resynchronize();
        } catch {
          await connection.stop();
        }
      });
      connection.onclose(scheduleRestart);
      void start();
      onCleanup(() => {
        active = false;
        clearTimeout(retry);
        void connection.stop();
      });
    });
  }

  private async invalidate(eventId?: string): Promise<void> {
    const affected: QueryFilters[] = [
      { queryKey: getGetDemoSessionQueryKey() },
      { queryKey: getListEventsQueryKey() },
      { queryKey: getGetEventStatisticsQueryKey() },
      eventId
        ? { queryKey: getGetEventQueryKey(eventId) }
        : {
            predicate: (query) =>
              typeof query.queryKey[0] === "string" &&
              query.queryKey[0].startsWith(getGetEventQueryKey("")[0]),
          },
    ];
    await Promise.all(
      affected.map(async (filters) => {
        // Invalidation alone reuses an in-flight first read, which may predate the commit.
        await this.queries.cancelQueries(filters);
        await this.queries.invalidateQueries(filters);
      }),
    );
  }
}
