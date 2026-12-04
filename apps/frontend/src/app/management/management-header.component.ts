import { Component, inject, signal } from "@angular/core";
import { Router, RouterLink } from "@angular/router";
import { apiProblemMessage } from "../api/api-error";
import { AuthService } from "../auth/auth.service";

@Component({
  selector: "app-management-header",
  imports: [RouterLink],
  template: `
    <header
      class="flex items-center justify-between gap-4 border-b border-gray-300 bg-off-white px-[clamp(1rem,5vw,4rem)] py-4 dark:border-gray-700 dark:bg-gray-900"
    >
      <a routerLink="/" class="text-xl font-extrabold dark:text-off-white">DelivR</a>
      <div class="flex items-center gap-4">
        <a routerLink="/statistics" class="font-bold text-violet-800 underline dark:text-violet-400"
          >Dashboard</a
        >
        <a routerLink="/events" class="font-bold text-violet-800 underline dark:text-violet-400"
          >Events</a
        >
        <span class="hidden text-right sm:grid"
          ><strong class="dark:text-off-white">{{ auth.user()?.fullName }}</strong
          ><small class="text-gray-500 dark:text-gray-300">{{ auth.user()?.email }}</small></span
        >
        <button
          class="cursor-pointer rounded-ms border border-gray-800 bg-off-white px-3.5 py-2.5 font-bold focus-visible:outline-3 focus-visible:outline-offset-2 focus-visible:outline-violet-600 disabled:cursor-wait disabled:opacity-65 dark:border-gray-300 dark:bg-gray-900 dark:text-off-white"
          type="button"
          (click)="logout()"
          [disabled]="signingOut()"
        >
          Sign out
        </button>
      </div>
    </header>
    @if (error()) {
      <p
        class="mx-auto mt-4 max-w-6xl border-l-4 border-red-700 bg-red-100 px-4 py-3 text-red-800"
        role="alert"
      >
        {{ error() }}
      </p>
    }
  `,
})
export class ManagementHeaderComponent {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly signingOut = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async logout(): Promise<void> {
    this.signingOut.set(true);
    const result = await this.auth.logout();
    if (!result.ok) {
      this.error.set(apiProblemMessage(result.problem));
      this.signingOut.set(false);
      return;
    }
    await this.router.navigateByUrl("/login");
  }
}
