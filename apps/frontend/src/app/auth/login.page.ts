import { Component, inject, signal } from "@angular/core";
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from "@angular/forms";
import { Router, RouterLink } from "@angular/router";
import { AuthService, type LoginProblem, type LoginValidation } from "./auth.service";

@Component({
  selector: "app-login-page",
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: "./login.page.html",
  host: { class: "block min-h-dvh" },
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly form = new FormGroup({
    email: new FormControl("", {
      nonNullable: true,
      validators: [Validators.required, Validators.email],
    }),
    password: new FormControl("", { nonNullable: true, validators: [Validators.required] }),
  });
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly validation = signal<LoginValidation | null>(null);

  protected async submit(): Promise<void> {
    if (this.form.invalid || this.submitting()) {
      this.form.markAllAsTouched();
      return;
    }
    this.submitting.set(true);
    this.error.set(null);
    this.validation.set(null);
    try {
      const { email, password } = this.form.getRawValue();
      const result = await this.auth.login(email, password);
      if (!result.ok) {
        this.showProblem(result.problem);
        return;
      }
      await this.router.navigateByUrl("/");
    } finally {
      this.submitting.set(false);
    }
  }

  private showProblem(problem: LoginProblem): void {
    switch (problem.kind) {
      case "validation":
        this.validation.set(problem.fields);
        break;
      case "unauthorized":
        this.error.set("The provided credentials are invalid.");
        break;
      case "network":
        this.error.set("The server could not be reached. Try again.");
        break;
      case "problem":
        this.error.set(problem.detail ?? problem.title);
        break;
      case "unexpected":
        this.error.set("The request could not be completed.");
        break;
    }
  }
}
