import { HttpErrorResponse } from '@angular/common/http';

/** Status 0 is a network failure. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
    readonly code?: string,
    readonly fields: Readonly<Record<string, string[]>> = {},
  ) {
    super(message);
  }

  get offline(): boolean {
    return this.status === 0;
  }

  get isValidation(): boolean {
    return this.status === 400 && Object.keys(this.fields).length > 0;
  }

  field(name: string): string | null {
    return this.fields[name]?.[0] ?? null;
  }

  static from(response: HttpErrorResponse): ApiError {
    const problem = typeof response.error === 'object' && response.error ? response.error : {};
    return new ApiError(
      response.status,
      problem.title ?? response.statusText ?? '',
      problem.code,
      problem.errors ?? {},
    );
  }
}
