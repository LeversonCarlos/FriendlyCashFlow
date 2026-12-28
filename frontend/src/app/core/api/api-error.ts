import { HttpErrorResponse } from '@angular/common/http';

/** A failure answered by the API as RFC 9457 problem details, or a network failure when `status` is 0. */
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

  /** The first message reported for a field, if any. */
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
