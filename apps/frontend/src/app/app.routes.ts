import { Routes } from "@angular/router";
import { authenticatedGuard, anonymousGuard } from "./auth/auth.guard";

export const routes: Routes = [
  {
    path: "playground",
    loadComponent: () => import("./demo/playground.page").then((module) => module.PlaygroundPage),
  },
  {
    path: "statistics",
    canActivate: [authenticatedGuard],
    loadComponent: () => import("./events/statistics.page").then((module) => module.StatisticsPage),
  },
  {
    path: "events/:eventId",
    canActivate: [authenticatedGuard],
    loadComponent: () =>
      import("./events/event-detail.page").then((module) => module.EventDetailPage),
  },
  {
    path: "events",
    canActivate: [authenticatedGuard],
    loadComponent: () =>
      import("./events/event-history.page").then((module) => module.EventHistoryPage),
  },
  {
    path: "login",
    canActivate: [anonymousGuard],
    loadComponent: () => import("./auth/login.page").then((module) => module.LoginPage),
  },
  {
    path: "projects/:projectId",
    canActivate: [authenticatedGuard],
    loadComponent: () =>
      import("./projects/project-detail.page").then((module) => module.ProjectDetailPage),
  },
  {
    path: "",
    canActivate: [authenticatedGuard],
    loadComponent: () =>
      import("./management/management-shell.page").then((module) => module.ManagementShellPage),
  },
  { path: "**", redirectTo: "" },
];
