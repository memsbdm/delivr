import { HttpErrorResponse } from "@angular/common/http";

export interface ValidationProblem {
  readonly kind: "validation";
  readonly fields: Readonly<Record<string, readonly string[]>>;
}

export interface UnauthorizedProblem {
  readonly kind: "unauthorized";
}

export interface ServerProblem {
  readonly kind: "problem";
  readonly status: number;
  readonly title: string;
  readonly detail?: string;
}

export interface NetworkProblem {
  readonly kind: "network";
}

export interface UnexpectedProblem {
  readonly kind: "unexpected";
}

export type ApiProblem =
  | ValidationProblem
  | UnauthorizedProblem
  | ServerProblem
  | NetworkProblem
  | UnexpectedProblem;

export type ApiResult<TProblem = ApiProblem> =
  | { readonly ok: true }
  | { readonly ok: false; readonly problem: TProblem };

export function toApiProblem(error: unknown): ApiProblem {
  if (!(error instanceof HttpErrorResponse)) {
    return { kind: "unexpected" };
  }

  if (error.status === 0) {
    return { kind: "network" };
  }

  if (error.status === 401) {
    return { kind: "unauthorized" };
  }

  const validationFields = readValidationFields(error.error);
  if (error.status === 400 && validationFields !== null) {
    return { kind: "validation", fields: validationFields };
  }

  const details = readProblemDetails(error.error);
  return {
    kind: "problem",
    status: error.status,
    title: details?.title ?? "The request could not be completed.",
    ...(details?.detail === undefined ? {} : { detail: details.detail }),
  };
}

export function apiProblemMessage(problem: ApiProblem): string {
  switch (problem.kind) {
    case "validation":
      return "Some submitted fields are invalid.";
    case "unauthorized":
      return "Authentication is required.";
    case "network":
      return "The server could not be reached. Try again.";
    case "problem":
      return problem.detail ?? problem.title;
    case "unexpected":
      return "The request could not be completed.";
  }
}

function readValidationFields(body: unknown): Readonly<Record<string, readonly string[]>> | null {
  if (!isRecord(body) || !isRecord(body["errors"])) {
    return null;
  }

  const fields: Record<string, readonly string[]> = {};
  for (const [field, messages] of Object.entries(body["errors"])) {
    if (!Array.isArray(messages) || !messages.every((message) => typeof message === "string")) {
      return null;
    }
    fields[field] = messages;
  }
  return fields;
}

function readProblemDetails(
  body: unknown,
): { readonly title?: string; readonly detail?: string } | null {
  if (!isRecord(body)) {
    return null;
  }

  const title = body["title"];
  const detail = body["detail"];
  if (
    (title !== undefined && title !== null && typeof title !== "string") ||
    (detail !== undefined && detail !== null && typeof detail !== "string")
  ) {
    return null;
  }

  return {
    ...(typeof title === "string" ? { title } : {}),
    ...(typeof detail === "string" ? { detail } : {}),
  };
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
