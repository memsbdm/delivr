import { HttpErrorResponse } from "@angular/common/http";
import { Service, computed, inject } from "@angular/core";
import { QueryClient } from "@tanstack/angular-query";
import { toApiProblem, type ApiProblem, type ApiResult } from "../api/api-error";
import {
  getGetMeQueryKey,
  injectGetMe,
  injectLogin,
  injectLogout,
  type GetMeEndpointResponse,
} from "../api/generated/delivr";

export interface LoginValidation {
  readonly email?: string;
  readonly password?: string;
}

export type LoginProblem =
  | { readonly kind: "validation"; readonly fields: LoginValidation }
  | Exclude<ApiProblem, { readonly kind: "validation" }>;

export type LoginResult = ApiResult<LoginProblem>;

@Service()
export class AuthService {
  private readonly queryClient = inject(QueryClient);
  private readonly meQuery = injectGetMe<GetMeEndpointResponse, HttpErrorResponse>({
    query: { enabled: false, retry: false, staleTime: Infinity },
  });
  private readonly loginMutation = injectLogin<HttpErrorResponse>();
  private readonly logoutMutation = injectLogout<HttpErrorResponse>();
  readonly user = computed(() => this.meQuery.data() ?? null);

  async restore(): Promise<boolean> {
    const result = await this.meQuery.refetch();

    if (result.isSuccess) {
      return true;
    }

    if (result.error instanceof HttpErrorResponse && result.error.status === 401) {
      this.queryClient.removeQueries({ queryKey: getGetMeQueryKey() });
      return false;
    }

    throw result.error;
  }

  async login(email: string, password: string): Promise<LoginResult> {
    try {
      await this.loginMutation.mutateAsync({ data: { email, password } });
      const result = await this.meQuery.refetch();

      if (result.isError) {
        return { ok: false, problem: toLoginProblem(result.error) };
      }
      return { ok: true };
    } catch (error) {
      return { ok: false, problem: toLoginProblem(error) };
    }
  }

  async logout(): Promise<ApiResult> {
    try {
      await this.logoutMutation.mutateAsync();
      await this.queryClient.resetQueries({ queryKey: getGetMeQueryKey(), exact: true });
      this.queryClient.clear();
      return { ok: true };
    } catch (error) {
      return { ok: false, problem: toApiProblem(error) };
    }
  }
}

function toLoginProblem(error: unknown): LoginProblem {
  const problem = toApiProblem(error);
  if (problem.kind !== "validation") {
    return problem;
  }

  return {
    kind: "validation",
    fields: {
      email: problem.fields["email"]?.at(0),
      password: problem.fields["password"]?.at(0),
    },
  };
}
