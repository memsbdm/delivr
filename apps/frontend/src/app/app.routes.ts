import { Routes } from "@angular/router";
import { authenticatedGuard, anonymousGuard } from "./auth/auth.guard";

export const routes: Routes = [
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
