import { Component, inject, signal } from "@angular/core";
import { Router } from "@angular/router";
import { apiProblemMessage } from "../api/api-error";
import { AuthService } from "../auth/auth.service";

@Component({
  selector: "app-management-shell-page",
  templateUrl: "./management-shell.page.html",
  host: { class: "block min-h-dvh bg-gray-100 text-gray-800" },
})
export class ManagementShellPage {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly signingOut = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async logout(): Promise<void> {
    this.signingOut.set(true);
    this.error.set(null);
    const result = await this.auth.logout();
    if (!result.ok) {
      this.error.set(apiProblemMessage(result.problem));
      this.signingOut.set(false);
      return;
    }
    await this.router.navigateByUrl("/login");
  }
}
