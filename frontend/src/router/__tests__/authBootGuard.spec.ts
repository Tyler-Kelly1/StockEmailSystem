import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createPinia, setActivePinia } from 'pinia';
import { createMemoryHistory } from 'vue-router';
import { flushPromises, mount } from '@vue/test-utils';
import { createAppRouter } from '@/router';
import { useAuthStore } from '@/stores/authStore';
import { authService } from '@/services/authService';
import { digestConfigService } from '@/services/digestConfigService';
import { emailHistoryService } from '@/services/emailHistoryService';
import { createVuetifyInstance } from '@/plugins/vuetify';
import App from '@/App.vue';

describe('authStore & router boot hydration gate', () => {
  beforeEach(() => {
    setActivePinia(createPinia());
    vi.restoreAllMocks();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('hydrates authStore on 200 and allows access to protected routes', async () => {
    const getMeSpy = vi.spyOn(authService, 'getMe').mockResolvedValueOnce({
      success: true,
      data: {
        uuid: 'u-1',
        userName: 'Tyler',
        email: 'tyler@example.com',
        subscriptionPlan: 'Pro',
      },
    });

    const router = createAppRouter(createMemoryHistory());
    await router.push('/dashboard');
    await router.isReady();

    const authStore = useAuthStore();
    expect(getMeSpy).toHaveBeenCalledTimes(1);
    expect(authStore.user?.userName).toBe('Tyler');
    expect(router.currentRoute.value.path).toBe('/dashboard');
  });

  it('redirects to /login when GET /api/auth/me returns 401', async () => {
    vi.spyOn(authService, 'getMe').mockResolvedValueOnce({
      success: false,
      errorMessage: 'You are not signed in.',
      type: 401,
    });

    const router = createAppRouter(createMemoryHistory());
    await router.push('/dashboard/digest');
    await router.isReady();

    expect(router.currentRoute.value.path).toBe('/login');
    expect(router.currentRoute.value.query.redirect).toBe('/dashboard/digest');
  });

  it('redirects to /500 (NEVER /login) when GET /api/auth/me returns 500', async () => {
    vi.spyOn(authService, 'getMe').mockResolvedValueOnce({
      success: false,
      errorMessage: 'Server unavailable.',
      type: 500,
    });

    const router = createAppRouter(createMemoryHistory());
    await router.push('/dashboard');
    await router.isReady();

    expect(router.currentRoute.value.path).toBe('/500');
    expect(router.currentRoute.value.query.from).toBe('/dashboard');
  });

  it('redirects to /500 (NEVER /login) when GET /api/auth/me fails with network type: 0', async () => {
    vi.spyOn(authService, 'getMe').mockResolvedValueOnce({
      success: false,
      errorMessage: 'Unable to reach the server. Please check your connection.',
      type: 0,
    });

    const router = createAppRouter(createMemoryHistory());
    await router.push('/dashboard/account');
    await router.isReady();

    expect(router.currentRoute.value.path).toBe('/500');
    expect(router.currentRoute.value.query.from).toBe('/dashboard/account');
  });

  it('bypasses /api/auth/me on public and error routes (/, /login, /signup, /401, /500)', async () => {
    const getMeSpy = vi.spyOn(authService, 'getMe');
    const router = createAppRouter(createMemoryHistory());

    for (const path of ['/', '/login', '/signup', '/401', '/500']) {
      await router.push(path);
      await router.isReady();
      expect(router.currentRoute.value.path).toBe(path);
    }

    expect(getMeSpy).not.toHaveBeenCalled();
  });

  it('recovers from /500 via Retry button resetting authStore and re-running GET /api/auth/me', async () => {
    const getMeSpy = vi
      .spyOn(authService, 'getMe')
      .mockResolvedValueOnce({
        success: false,
        errorMessage: 'Unable to reach the server. Please check your connection.',
        type: 0,
      })
      .mockResolvedValueOnce({
        success: true,
        data: {
          uuid: 'u-1',
          userName: 'Tyler',
          email: 'tyler@example.com',
          subscriptionPlan: 'Free',
        },
      });
    vi.spyOn(digestConfigService, 'getJobs').mockResolvedValue({
      success: true,
      data: [],
    });
    vi.spyOn(emailHistoryService, 'getHistory').mockResolvedValue({
      success: true,
      data: { items: [], stats: { totalSent: 0, lastSentAtUtc: null } },
    });

    const pinia = createPinia();
    setActivePinia(pinia);
    const router = createAppRouter(createMemoryHistory());

    await router.push('/dashboard');
    await router.isReady();
    expect(router.currentRoute.value.path).toBe('/500');

    const wrapper = mount(App, {
      global: {
        plugins: [pinia, createVuetifyInstance(), router],
      },
    });
    await flushPromises();

    const retryBtn = wrapper.find('[data-testid="server-error-retry-btn"]');
    expect(retryBtn.exists()).toBe(true);

    await retryBtn.trigger('click');
    await flushPromises();

    expect(getMeSpy).toHaveBeenCalledTimes(2);
    expect(router.currentRoute.value.path).toBe('/dashboard');

    wrapper.unmount();
  });
});
