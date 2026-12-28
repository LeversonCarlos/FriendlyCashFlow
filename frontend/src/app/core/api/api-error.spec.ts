import { HttpErrorResponse } from '@angular/common/http';
import { ApiError } from './api-error';

describe('ApiError', () => {
  it('carries the message and the fields of a problem details answer', () => {
    const error = ApiError.from(
      new HttpErrorResponse({
        status: 400,
        error: {
          title: 'Alguns campos estão inválidos.',
          code: 'validation',
          errors: { text: ['Informe a descrição.', 'Muito longa.'] },
        },
      }),
    );

    expect(error.message).toBe('Alguns campos estão inválidos.');
    expect(error.code).toBe('validation');
    expect(error.isValidation).toBe(true);
    expect(error.field('text')).toBe('Informe a descrição.');
    expect(error.field('value')).toBeNull();
  });

  it('is not a validation failure without fields', () => {
    const error = ApiError.from(
      new HttpErrorResponse({ status: 400, error: { title: 'Valor inválido.' } }),
    );

    expect(error.isValidation).toBe(false);
    expect(error.message).toBe('Valor inválido.');
  });

  it('recognises a call that never reached the server', () => {
    const error = ApiError.from(
      new HttpErrorResponse({ status: 0, error: new ProgressEvent('error') }),
    );

    expect(error.offline).toBe(true);
    expect(error.fields).toEqual({});
  });

  it('survives an answer that is not problem details', () => {
    const error = ApiError.from(
      new HttpErrorResponse({ status: 502, statusText: 'Bad Gateway', error: '<html>…</html>' }),
    );

    expect(error.status).toBe(502);
    expect(error.message).toBe('Bad Gateway');
    expect(error.offline).toBe(false);
  });
});
