import { Service } from "@angular/core";
import { apiProblemMessage, toApiProblem } from "../api/api-error";

@Service()
export class EventService {
  errorMessage(error: unknown): string {
    const problem = toApiProblem(error);
    if (problem.kind === "problem" && problem.status === 404)
      return "This event does not exist or belongs to another organization.";
    if (problem.kind === "validation")
      return problem.fields["filter"]?.[0] ?? "Check the history filters and try again.";
    return apiProblemMessage(problem);
  }
}
