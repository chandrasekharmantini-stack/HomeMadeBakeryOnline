import { HttpErrorResponse } from '@angular/common/http';
import { ApiProblem } from '../models/api.models';

export function asProblem(error: unknown): ApiProblem | null {
  if (error instanceof HttpErrorResponse && error.error && typeof error.error === 'object') {
    return error.error as ApiProblem;
  }
  return null;
}

/** Turns any HTTP failure into a message that is safe to show to the user. */
export function apiErrorMessage(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (!(error instanceof HttpErrorResponse)) return fallback;
  if (error.status === 0) return 'Unable to reach the server. Check your connection and try again.';
  if (error.status === 429) return 'Too many attempts. Please wait a minute and try again.';
  if (error.status >= 500) return 'The server ran into a problem. Please try again shortly.';

  const problem = asProblem(error);
  if (problem?.errors) {
    const messages = Object.values(problem.errors).flat();
    if (messages.length) return messages.join(' ');
  }
  return problem?.detail || problem?.title || fallback;
}
