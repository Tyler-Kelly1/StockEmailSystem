import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  NETWORK_ERROR_MESSAGE,
  authService,
  catalogService,
  digestConfigService,
  emailHistoryService,
  requestJson,
  requestVoid,
} from '@/services';

function mockJsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function clearCookies(): void {
  if (typeof document === 'undefined') {
    return;
  }
  const cookies = document.cookie.split(';');
  for (const cookie of cookies) {
    const eqPos = cookie.indexOf('=');
    const name = (eqPos > -1 ? cookie.slice(0, eqPos) : cookie).trim();
    if (name) {
      document.cookie = `${name}=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/`;
    }
  }
}

describe('httpClient and consumer-independent services', () => {
  const fetchMock = vi.fn<typeof fetch>();

  beforeEach(() => {
    vi.stubGlobal('fetch', fetchMock);
    fetchMock.mockReset();
    clearCookies();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('returns narrowed APIResponse<T> on success and sends credentials: include', async () => {
    fetchMock.mockResolvedValueOnce(
      mockJsonResponse(200, {
        uuid: 'u-1',
        userName: 'Tyler',
        email: 'tyler@example.com',
        subscriptionPlan: 'Pro',
      }),
    );

    const res = await authService.getMe();

    expect(res.success).toBe(true);
    if (res.success) {
      expect(res.data.userName).toBe('Tyler');
      expect(res.data.subscriptionPlan).toBe('Pro');
    }

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe('/api/auth/me');
    expect(init?.credentials).toBe('include');
    const headers = new Headers(init?.headers);
    expect(headers.get('X-CSRF')).toBeNull();
  });

  it('returns { success: true } without data for void endpoints', async () => {
    document.cookie = 'XSRF-TOKEN=token-123; path=/';
    fetchMock.mockResolvedValueOnce(new Response(null, { status: 204 }));

    const res = await requestVoid('/api/digest/jobs/job-1', {
      method: 'DELETE',
    });

    expect(res).toEqual({ success: true });
    const [, init] = fetchMock.mock.calls[0];
    const headers = new Headers(init?.headers);
    expect(headers.get('X-CSRF')).toBe('1');
    expect(headers.get('X-XSRF-TOKEN')).toBe('token-123');
    expect(init?.credentials).toBe('include');
  });

  it('returns type: 0 on network failures without throwing', async () => {
    fetchMock.mockRejectedValueOnce(new TypeError('Failed to fetch'));

    const res = await authService.getMe();

    expect(res).toEqual({
      success: false,
      errorMessage: NETWORK_ERROR_MESSAGE,
      type: 0,
    });
  });

  it('sanitizes backend error responses and never exposes raw stack traces or paths', async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(
        '403 User not authorized for /api/internal/admin at StockEmailSystem.WebApi.Program.cs:42',
        { status: 403 },
      ),
    );

    const res = await requestJson('/api/account', { method: 'GET' });

    expect(res.success).toBe(false);
    if (!res.success) {
      expect(res.type).toBe(403);
      expect(res.errorMessage).toBe('User is not Authorized');
      expect(res.errorMessage).not.toContain('/api/');
      expect(res.errorMessage).not.toContain('Program.cs');
    }
  });

  it('injects X-CSRF: 1 and X-XSRF-TOKEN on POST, PUT, PATCH, DELETE', async () => {
    document.cookie = 'XSRF-TOKEN=abc%2B123; path=/';
    fetchMock.mockResolvedValue(
      mockJsonResponse(200, {
        jobId: 'j-1',
        triggerTimeStamp: '08:00',
        displayName: 'Morning',
        isEnabled: true,
        updatedAtUtc: '2026-12-02T00:00:00Z',
        selectedServices: [],
      }),
    );

    await digestConfigService.reorderJobServices('j-1', {
      orderedServices: ['NVDA_TICKER'],
    });

    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe('/api/digest/jobs/j-1/order');
    expect(init?.method).toBe('PATCH');
    expect(init?.credentials).toBe('include');
    const headers = new Headers(init?.headers);
    expect(headers.get('X-CSRF')).toBe('1');
    expect(headers.get('X-XSRF-TOKEN')).toBe('abc+123');
  });

  it('bootstraps GET /api/auth/csrf before login when XSRF-TOKEN cookie is absent', async () => {
    fetchMock
      .mockImplementationOnce(async () => {
        document.cookie = 'XSRF-TOKEN=fresh-csrf-token; path=/';
        return new Response(null, { status: 204 });
      })
      .mockResolvedValueOnce(
        mockJsonResponse(200, {
          uuid: 'u-1',
          userName: 'Tyler',
          email: 'tyler@example.com',
          subscriptionPlan: 'Free',
        }),
      );

    const res = await authService.login({
      emailOrUserName: 'tyler@example.com',
      password: 'Password123!',
    });

    expect(res.success).toBe(true);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(fetchMock.mock.calls[0][0]).toBe('/api/auth/csrf');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/auth/login');

    const loginHeaders = new Headers(fetchMock.mock.calls[1][1]?.headers);
    expect(loginHeaders.get('X-CSRF')).toBe('1');
    expect(loginHeaders.get('X-XSRF-TOKEN')).toBe('fresh-csrf-token');
  });

  it('fetches catalog resources via separate endpoints', async () => {
    fetchMock
      .mockResolvedValueOnce(mockJsonResponse(200, []))
      .mockResolvedValueOnce(mockJsonResponse(200, []))
      .mockResolvedValueOnce(mockJsonResponse(200, {}))
      .mockResolvedValueOnce(mockJsonResponse(200, { validSlots: ['08:00'] }));

    await Promise.all([
      catalogService.getServices(),
      catalogService.getDataSources(),
      catalogService.getCompatibilityMap(),
      catalogService.getValidSlots(),
    ]);

    const calledUrls = fetchMock.mock.calls.map(([url]) => url);
    expect(calledUrls).toEqual([
      '/api/catalog/services',
      '/api/catalog/datasources',
      '/api/catalog/compatibility',
      '/api/catalog/slots',
    ]);
  });

  it('falls back cleanly to empty stub for emailHistoryService when endpoint returns 404', async () => {
    fetchMock.mockResolvedValueOnce(new Response(null, { status: 404 }));

    const res = await emailHistoryService.getHistory();

    expect(res).toEqual({
      success: true,
      data: {
        items: [],
        stats: { totalSent: 0, lastSentAtUtc: null },
      },
    });
  });
});
