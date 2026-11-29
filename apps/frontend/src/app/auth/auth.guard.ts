import { inject } from "@angular/core";
import { CanActivateFn, Router } from "@angular/router";
import { AuthService } from "./auth.service";

export const authenticatedGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return auth.user() !== null || (await auth.restore()) ? true : router.createUrlTree(["/login"]);
};

export const anonymousGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return auth.user() !== null || (await auth.restore()) ? router.createUrlTree(["/"]) : true;
};
