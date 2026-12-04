import { Component, inject } from "@angular/core";
import { RouterOutlet } from "@angular/router";
import { HistoryRealtimeService } from "./events/history-realtime.service";

@Component({
  imports: [RouterOutlet],
  selector: "app-root",
  styleUrl: "./app.css",
  templateUrl: "./app.html",
})
export class App {
  private readonly realtime = inject(HistoryRealtimeService);
}
