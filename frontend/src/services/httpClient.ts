import type { APIResponse } from '@/types/api';

export type HttpMethod = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';

export interface RequestOptions {
  method?: HttpMethod;
  body?: unknown;
  statusMessages?: Partial<Record<number, string>>;
  ensureCsrf?: boolean;
  signal?: AbortSignal;
}

const MUTATING_METHODS: ReadonlySet<HttpMethod> = new Set([
  'POST',
  'PUT',
  'PATCH',
  'DELETE',
]);

const DEFAULT_STATUS_MESSAGES: Readonly<Record<number, string>> = {
  400: 'Please review your input and try again.',
  401: 'Authentication required. Please sign in to continue.',
  403: 'User is not Authorized',
  404: 'The requested resource could not be found.',
  409: 'This request conflicts with an existing record.',
  422: 'The submitted information could not be processed.',
  423: 'Account is temporarily locked. Please try again later.',
  429: 'Too many requests. Please wait a moment and try again.',
  500: 'An unexpected server error occurred. Please try again.',
  502: 'Service temporarily unavailable. Please try again.',
  503: 'Service temporarily unavailable. Please try again.',
  504: 'The server took too long to respond. Please try again.',
};

export const NETWORK_ERROR_MESSAGE =
  'Unable to reach the server. Please check your connection.';

export function readCookie(name: string): string | null {
  if (typeof document === 'undefined' || !document.cookie) {
    return null;
  }

  const encodedName = `${encodeURIComponent(name)}=`;
  const parts = document.cookie.split(';');

  for (const part of parts) {
    const trimmed = part.trim();
    if (trimmed.startsWith(encodedName)) {
      const rawValue = trimmed.slice(encodedName.length);
      try {
        return decodeURIComponent(rawValue);
      } catch {
        return rawValue;
      }
    }
  }

  return null;
}

export function getSanitizedErrorMessage(
  status: number,
  overrides?: Partial<Record<number, string>>,
): string {
  if (overrides && overrides[status]) {
    return overrides[status];
  }

  if (DEFAULT_STATUS_MESSAGES[status]) {
    return DEFAULT_STATUS_MESSAGES[status];
  }

  if (status >= 500) {
    return 'An unexpected server error occurred. Please try again.';
  }

  if (status >= 400) {
    return 'The request could not be completed. Please try again.';
  }

  return 'An unexpected error occurred. Please try again.';
}

async function bootstrapCsrfCookie(signal?: AbortSignal): Promise<APIResponse<void>> {
  try {
    const res = await fetch('/api/auth/csrf', {
      method: 'GET',
      credentials: 'include',
      headers: {
        Accept: 'application/json',
      },
      signal,
    });

    if (!res.ok) {
      return {
        success: false,
        errorMessage: getSanitizedErrorMessage(res.status),
        type: res.status,
      };
    }

    return { success: true };
  } catch {
    return {
      success: false,
      errorMessage: NETWORK_ERROR_MESSAGE,
      type: 0,
    };
  }
}

function buildHeaders(method: HttpMethod, hasBody: boolean): Headers {
  const headers = new Headers();
  headers.set('Accept', 'application/json');

  if (hasBody) {
    headers.set('Content-Type', 'application/json');
  }

  if (MUTATING_METHODS.has(method)) {
    headers.set('X-CSRF', '1');
    const xsrfToken = readCookie('XSRF-TOKEN');
    if (xsrfToken) {
      headers.set('X-XSRF-TOKEN', xsrfToken);
    }
  }

  return headers;
}

export async function requestJson<T>(
  url: string,
  options: RequestOptions = {},
): Promise<APIResponse<T>> {
  const method: HttpMethod = options.method ?? 'GET';

  if (
    MUTATING_METHODS.has(method) &&
    options.ensureCsrf &&
    !readCookie('XSRF-TOKEN')
  ) {
    const csrfResult = await bootstrapCsrfCookie(options.signal);
    if (!csrfResult.success) {
      return csrfResult;
    }
  }

  const hasBody = options.body !== undefined;
  const headers = buildHeaders(method, hasBody);

  try {
    const response = await fetch(url, {
      method,
      credentials: 'include',
      headers,
      body: hasBody ? JSON.stringify(options.body) : undefined,
      signal: options.signal,
    });

    if (!response.ok) {
      return {
        success: false,
        errorMessage: getSanitizedErrorMessage(
          response.status,
          options.statusMessages,
        ),
        type: response.status,
      };
    }

    try {
      const data = (await response.json()) as T;
      return {
        success: true,
        data,
      } as APIResponse<T>;
    } catch {
      return {
        success: false,
        errorMessage: 'Unexpected response format from server.',
        type: response.status,
      };
    }
  } catch {
    return {
      success: false,
      errorMessage: NETWORK_ERROR_MESSAGE,
      type: 0,
    };
  }
}

export async function requestVoid(
  url: string,
  options: RequestOptions = {},
): Promise<APIResponse<void>> {
  const method: HttpMethod = options.method ?? 'GET';

  if (
    MUTATING_METHODS.has(method) &&
    options.ensureCsrf &&
    !readCookie('XSRF-TOKEN')
  ) {
    const csrfResult = await bootstrapCsrfCookie(options.signal);
    if (!csrfResult.success) {
      return csrfResult;
    }
  }

  const hasBody = options.body !== undefined;
  const headers = buildHeaders(method, hasBody);

  try {
    const response = await fetch(url, {
      method,
      credentials: 'include',
      headers,
      body: hasBody ? JSON.stringify(options.body) : undefined,
      signal: options.signal,
    });

    if (!response.ok) {
      return {
        success: false,
        errorMessage: getSanitizedErrorMessage(
          response.status,
          options.statusMessages,
        ),
        type: response.status,
      };
    }

    return { success: true };
  } catch {
    return {
      success: false,
      errorMessage: NETWORK_ERROR_MESSAGE,
      type: 0,
    };
  }
}
