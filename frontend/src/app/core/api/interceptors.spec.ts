import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Session } from '../auth/session';
import { Preferences } from '../preferences';
import { ApiError } from './api-error';
import {
  countedAccountsInterceptor,
  credentialsInterceptor,
  problemDetailsInterceptor,
  sessionRenewalInterceptor,
} from './interceptors';

describe('API interceptors', () => {
  let http: HttpClient;
  let server: HttpTestingController;
  let session: { accessToken: string | null; renew: ReturnType<typeof vi.fn> };
  let router: { url: string; navigate: ReturnType<typeof vi.fn> };
  let countInactive: boolean;

  /** Lets the promise of the renewal settle before the retried call is looked for. */
  const settle = () => new Promise((resolve) => setTimeout(resolve));

  beforeEach(() => {
    session = { accessToken: 'old-token', renew: vi.fn() };
    router = { url: '/entries', navigate: vi.fn() };
    countInactive = false;

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(
          withInterceptors([
            credentialsInterceptor,
            countedAccountsInterceptor,
            problemDetailsInterceptor,
            sessionRenewalInterceptor,
          ]),
        ),
        provideHttpClientTesting(),
        { provide: Session, useValue: session },
        { provide: Router, useValue: router },
        {
          provide: Preferences,
          useValue: { language: () => 'en-US', countInactive: () => countInactive },
        },
      ],
    });
    http = TestBed.inject(HttpClient);
    server = TestBed.inject(HttpTestingController);
  });

  afterEach(() => server.verify());

  it('asks the readings to count the accounts out of use while the person wants them counted', () => {
    http.get('/api/v1/dashboard').subscribe();
    expect(server.expectOne('/api/v1/dashboard').request.params.has('includeInactive')).toBe(false);

    countInactive = true;
    http.get('/api/v1/dashboard').subscribe();
    http.get('/api/v1/accounts', { params: { includeInactive: 'false' } }).subscribe();
    http.post('/api/v1/entries', {}).subscribe();
    http.get('/i18n/pt-BR.json').subscribe();

    server.expectOne('/api/v1/dashboard?includeInactive=true');
    server.expectOne('/api/v1/accounts?includeInactive=false');
    server.expectOne('/api/v1/entries');
    server.expectOne('/i18n/pt-BR.json');
  });

  it('sends the token and the language to the API, and to nobody else', () => {
    http.get('/api/v1/accounts').subscribe();
    http.get('/i18n/en-US.json').subscribe();

    const api = server.expectOne('/api/v1/accounts');
    expect(api.request.headers.get('Authorization')).toBe('Bearer old-token');
    expect(api.request.headers.get('Accept-Language')).toBe('en-US');
    api.flush([]);

    const file = server.expectOne('/i18n/en-US.json');
    expect(file.request.headers.has('Authorization')).toBe(false);
    file.flush({});
  });

  it('renews an expired session once and repeats the call', async () => {
    session.renew.mockImplementation(() => {
      session.accessToken = 'new-token';
      return Promise.resolve(true);
    });

    const answer = firstValueFrom(http.get<string[]>('/api/v1/accounts'));
    server.expectOne('/api/v1/accounts').flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    const retried = server.expectOne('/api/v1/accounts');
    expect(retried.request.headers.get('Authorization')).toBe('Bearer new-token');
    retried.flush(['Carteira']);

    expect(await answer).toEqual(['Carteira']);
    expect(session.renew).toHaveBeenCalledTimes(1);
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('sends the user to sign in, remembering the page, when the session cannot be renewed', async () => {
    session.renew.mockResolvedValue(false);

    const answer = firstValueFrom(http.get('/api/v1/accounts')).catch((error: unknown) => error);
    server.expectOne('/api/v1/accounts').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(await answer).toBeInstanceOf(ApiError);
    expect(router.navigate).toHaveBeenCalledWith(['/sign-in'], {
      queryParams: { returnTo: '/entries' },
    });
  });

  it('hands failures over as ApiError with the message written by the API', async () => {
    const answer = firstValueFrom(http.post('/api/v1/accounts', {})).catch(
      (error: unknown) => error,
    );
    server
      .expectOne('/api/v1/accounts')
      .flush(
        { title: 'Some fields are invalid.', errors: { text: ['Required.'] } },
        { status: 400, statusText: 'Bad Request' },
      );

    const error = (await answer) as ApiError;
    expect(error).toBeInstanceOf(ApiError);
    expect(error.field('text')).toBe('Required.');
    expect(session.renew).not.toHaveBeenCalled();
  });
});
