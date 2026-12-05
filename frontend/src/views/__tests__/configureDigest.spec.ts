import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createPinia, setActivePinia } from 'pinia';
import { createMemoryHistory } from 'vue-router';
import { flushPromises, mount } from '@vue/test-utils';
import { createAppRouter } from '@/router';
import { createVuetifyInstance } from '@/plugins/vuetify';
import { useAuthStore } from '@/stores/authStore';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';
import { accountService } from '@/services/accountService';
import { catalogService } from '@/services/catalogService';
import { digestConfigService } from '@/services/digestConfigService';
import type { DigestJobDto } from '@/types/digest';
import type {
  CompatibilityMap,
  PublicDataSourceDto,
  PublicServiceDto,
} from '@/types/catalog';
import App from '@/App.vue';

const MOCK_SERVICES: PublicServiceDto[] = [
  {
    service: 'NVDA_TICKER',
    displayName: 'NVIDIA (NVDA)',
    description: 'NVIDIA daily price & sentiment intelligence',
    category: 'Equities',
    sortOrder: 1,
    isActive: true,
  },
  {
    service: 'MSFT_TICKER',
    displayName: 'Microsoft (MSFT)',
    description: 'Microsoft daily price & sentiment intelligence',
    category: 'Equities',
    sortOrder: 2,
    isActive: true,
  },
  {
    service: 'TEST_MOCK',
    displayName: 'Test Mock Source',
    description: 'Synthetic test block',
    category: 'Testing',
    sortOrder: 3,
    isActive: true,
  },
  {
    service: 'LEGACY_CRYPTO',
    displayName: 'Legacy Crypto Feed',
    description: 'Retired service no longer accepting new signups',
    category: 'Legacy',
    sortOrder: 99,
    isActive: false,
  },
];

const MOCK_DATASOURCES: PublicDataSourceDto[] = [
  {
    dataSource: 'Databento',
    displayName: 'Databento Market Prices',
    description: 'OHLCV daily market bars',
    badgeLabel: 'Market OHLCV',
    sortOrder: 1,
    isActive: true,
  },
  {
    dataSource: 'ApifySentiment',
    displayName: 'Apify Social Sentiment',
    description: 'Community sentiment scrape',
    badgeLabel: 'Sentiment',
    sortOrder: 2,
    isActive: true,
  },
  {
    dataSource: 'ArbitraryDataClient',
    displayName: 'Arbitrary Test Client',
    description: 'Synthetic test payload',
    badgeLabel: 'Mock Feed',
    sortOrder: 3,
    isActive: true,
  },
];

const MOCK_COMPATIBILITY: CompatibilityMap = {
  NVDA_TICKER: ['Databento', 'ApifySentiment'],
  MSFT_TICKER: ['Databento', 'ApifySentiment'],
  TEST_MOCK: ['ArbitraryDataClient'],
  LEGACY_CRYPTO: ['Databento'],
};

function createSampleJob(): DigestJobDto {
  return {
    jobId: 'job-1',
    triggerTimeStamp: '08:00',
    displayName: 'Morning Market Brief',
    isEnabled: true,
    updatedAtUtc: '2026-12-02T12:00:00Z',
    selectedServices: [
      {
        service: 'NVDA_TICKER',
        displayOrder: 0,
        dataSources: ['Databento'],
      },
      {
        service: 'LEGACY_CRYPTO',
        displayOrder: 1,
        dataSources: ['Databento'],
      },
    ],
  };
}

describe('digestDraftStore & ConfigureDigestView', () => {
  beforeEach(() => {
    setActivePinia(createPinia());
    vi.restoreAllMocks();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('tracks dirty state, discards draft, and never rolls back form edits on Confirm save failure', async () => {
    vi.spyOn(digestConfigService, 'getJobs').mockResolvedValueOnce({
      success: true,
      data: [createSampleJob()],
    });
    vi.spyOn(digestConfigService, 'updateJob').mockResolvedValueOnce({
      success: false,
      errorMessage: 'Validation failed on server.',
      type: 400,
    });

    const store = useDigestDraftStore();
    await store.loadJobs();

    expect(store.isDirty).toBe(false);

    store.addService('MSFT_TICKER', ['Databento']);
    expect(store.isDirty).toBe(true);
    expect(store.draftJob?.selectedServices.map((s) => s.service)).toEqual([
      'NVDA_TICKER',
      'LEGACY_CRYPTO',
      'MSFT_TICKER',
    ]);

    // Confirm save fails -> form edits MUST NOT be rolled back
    const failRes = await store.commitConfirm();
    expect(failRes.success).toBe(false);
    expect(store.draftJob?.selectedServices.map((s) => s.service)).toEqual([
      'NVDA_TICKER',
      'LEGACY_CRYPTO',
      'MSFT_TICKER',
    ]);
    expect(store.isDirty).toBe(true);

    // Discard restores persisted snapshot
    store.discardDraft();
    expect(store.isDirty).toBe(false);
    expect(store.draftJob?.selectedServices.map((s) => s.service)).toEqual([
      'NVDA_TICKER',
      'LEGACY_CRYPTO',
    ]);
  });

  it('applies optimistic UI on reorderService and rolls back with notification on API failure', async () => {
    vi.spyOn(digestConfigService, 'getJobs').mockResolvedValueOnce({
      success: true,
      data: [createSampleJob()],
    });

    let rejectReorder!: (value: {
      success: false;
      errorMessage: string;
      type: number;
    }) => void;
    const reorderPromise = new Promise<{
      success: false;
      errorMessage: string;
      type: number;
    }>((resolve) => {
      rejectReorder = resolve;
    });

    vi.spyOn(digestConfigService, 'reorderJobServices').mockReturnValueOnce(
      reorderPromise,
    );

    const store = useDigestDraftStore();
    await store.loadJobs();

    expect(store.draftJob?.selectedServices.map((s) => s.service)).toEqual([
      'NVDA_TICKER',
      'LEGACY_CRYPTO',
    ]);

    // Trigger optimistic reorder
    const pendingCall = store.reorderService(0, 1);

    // Optimistic state updates immediately BEFORE server responds
    expect(store.draftJob?.selectedServices.map((s) => s.service)).toEqual([
      'LEGACY_CRYPTO',
      'NVDA_TICKER',
    ]);

    // Server returns 500 failure
    rejectReorder({
      success: false,
      errorMessage: 'An unexpected server error occurred. Please try again.',
      type: 500,
    });
    const res = await pendingCall;

    expect(res.success).toBe(false);
    // Automatic rollback restored exact pre-reorder order
    expect(store.draftJob?.selectedServices.map((s) => s.service)).toEqual([
      'NVDA_TICKER',
      'LEGACY_CRYPTO',
    ]);
    expect(store.notification?.color).toBe('error');
    expect(store.notification?.message).toContain('Could not save service order');
  });

  it('renders retired service badge, filters data sources by compatibilityMap, updates Email Preview live, and guards unsaved leave', async () => {
    vi.spyOn(catalogService, 'getServices').mockResolvedValue({
      success: true,
      data: MOCK_SERVICES,
    });
    vi.spyOn(catalogService, 'getDataSources').mockResolvedValue({
      success: true,
      data: MOCK_DATASOURCES,
    });
    vi.spyOn(catalogService, 'getCompatibilityMap').mockResolvedValue({
      success: true,
      data: MOCK_COMPATIBILITY,
    });
    vi.spyOn(catalogService, 'getValidSlots').mockResolvedValue({
      success: true,
      data: { validSlots: ['08:00', '08:30', '09:00'] },
    });
    vi.spyOn(digestConfigService, 'getJobs').mockResolvedValue({
      success: true,
      data: [createSampleJob()],
    });
    vi.spyOn(accountService, 'getAccount').mockResolvedValue({
      success: true,
      data: {
        uuid: 'u-1',
        userName: 'Tyler',
        email: 'tyler@example.com',
        subscriptionPlan: 'Pro',
        createdAtUtc: '2026-12-01T00:00:00Z',
      },
    });

    const pinia = createPinia();
    setActivePinia(pinia);

    const authStore = useAuthStore();
    authStore.setUser({
      uuid: 'u-1',
      userName: 'Tyler',
      email: 'tyler@example.com',
      subscriptionPlan: 'Pro',
    });

    const router = createAppRouter(createMemoryHistory());
    await router.push('/dashboard/digest');
    await router.isReady();

    const wrapper = mount(App, {
      global: {
        plugins: [pinia, createVuetifyInstance(), router],
      },
    });
    await flushPromises();

    const catalogStore = useCatalogStore();
    const digestStore = useDigestDraftStore();

    // 1. Inactive service is excluded from activeServices (autocomplete options),
    //    while existing retired service shows the "Retired" badge for removal.
    expect(catalogStore.activeServices.map((s) => s.service)).not.toContain(
      'LEGACY_CRYPTO',
    );
    expect(
      wrapper.find('[data-testid="retired-badge-LEGACY_CRYPTO"]').exists(),
    ).toBe(true);
    expect(
      wrapper.find('[data-testid="retired-badge-LEGACY_CRYPTO"]').text(),
    ).toContain('Retired');

    // 2. Live dummy-text Email Preview updates instantaneously on draft change
    expect(
      wrapper.find('[data-testid="preview-block-NVDA_TICKER"]').exists(),
    ).toBe(true);
    expect(
      wrapper.find('[data-testid="preview-block-TEST_MOCK"]').exists(),
    ).toBe(false);

    digestStore.addService('TEST_MOCK', ['ArbitraryDataClient']);
    await flushPromises();

    expect(
      wrapper.find('[data-testid="preview-block-TEST_MOCK"]').exists(),
    ).toBe(true);
    expect(
      wrapper.find('[data-testid="email-preview-sheet"]').text(),
    ).toContain('SELL EVERYTHING NOW! NOT A DRILL.');

    // Remove retired service -> disappears from both chips and preview
    digestStore.removeService('LEGACY_CRYPTO');
    await flushPromises();
    expect(
      wrapper.find('[data-testid="retired-badge-LEGACY_CRYPTO"]').exists(),
    ).toBe(false);
    expect(
      wrapper.find('[data-testid="preview-block-LEGACY_CRYPTO"]').exists(),
    ).toBe(false);

    // 3. Switch to Select Data Sources panel -> verify compatibilityMap filtering
    await wrapper.find('[data-testid="panel-tab-sources"]').trigger('click');
    await flushPromises();

    // NVDA_TICKER allows Databento & ApifySentiment, NOT ArbitraryDataClient
    expect(
      wrapper
        .find('[data-testid="source-checkbox-NVDA_TICKER-Databento"]')
        .exists(),
    ).toBe(true);
    expect(
      wrapper
        .find('[data-testid="source-checkbox-NVDA_TICKER-ApifySentiment"]')
        .exists(),
    ).toBe(true);
    expect(
      wrapper
        .find('[data-testid="source-checkbox-NVDA_TICKER-ArbitraryDataClient"]')
        .exists(),
    ).toBe(false);

    // TEST_MOCK allows ArbitraryDataClient, NOT Databento
    expect(
      wrapper
        .find('[data-testid="source-checkbox-TEST_MOCK-ArbitraryDataClient"]')
        .exists(),
    ).toBe(true);
    expect(
      wrapper
        .find('[data-testid="source-checkbox-TEST_MOCK-Databento"]')
        .exists(),
    ).toBe(false);

    // 4. Unsaved changes route leave guard blocks navigation and opens confirmation dialog
    expect(digestStore.isDirty).toBe(true);
    await router.push('/dashboard/account');
    await flushPromises();

    // Navigation was intercepted
    expect(router.currentRoute.value.path).toBe('/dashboard/digest');

    // Dialog cancel stays on page
    const stayBtn = document.body.querySelector(
      '[data-testid="unsaved-stay-btn"]',
    ) as HTMLButtonElement | null;
    expect(stayBtn).not.toBeNull();
    stayBtn?.click();
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/dashboard/digest');
    expect(digestStore.isDirty).toBe(true);

    // Attempt leave again and confirm discard
    await router.push('/dashboard/account');
    await flushPromises();
    const discardBtn = document.body.querySelector(
      '[data-testid="unsaved-discard-btn"]',
    ) as HTMLButtonElement | null;
    expect(discardBtn).not.toBeNull();
    discardBtn?.click();
    await vi.waitFor(() => {
      expect(router.currentRoute.value.path).toBe('/dashboard/account');
    });
    await flushPromises();

    expect(digestStore.isDirty).toBe(false);
    expect(router.currentRoute.value.path).toBe('/dashboard/account');

    wrapper.unmount();
  });

  it('handles DigestJobDto with displayName: null cleanly across store, EmailPreviewCard, ConfirmPanel, and commitConfirm', async () => {
    const nullNameJob: DigestJobDto = {
      jobId: 'job-null-name',
      triggerTimeStamp: '08:00',
      displayName: null,
      isEnabled: true,
      updatedAtUtc: '2026-12-02T12:00:00Z',
      selectedServices: [
        {
          service: 'NVDA_TICKER',
          displayOrder: 0,
          dataSources: ['Databento'],
        },
      ],
    };

    vi.spyOn(catalogService, 'getServices').mockResolvedValue({
      success: true,
      data: MOCK_SERVICES,
    });
    vi.spyOn(catalogService, 'getDataSources').mockResolvedValue({
      success: true,
      data: MOCK_DATASOURCES,
    });
    vi.spyOn(catalogService, 'getCompatibilityMap').mockResolvedValue({
      success: true,
      data: MOCK_COMPATIBILITY,
    });
    vi.spyOn(catalogService, 'getValidSlots').mockResolvedValue({
      success: true,
      data: { validSlots: ['08:00', '08:30'] },
    });
    vi.spyOn(digestConfigService, 'getJobs').mockResolvedValue({
      success: true,
      data: [nullNameJob],
    });
    const updateSpy = vi
      .spyOn(digestConfigService, 'updateJob')
      .mockResolvedValueOnce({
        success: true,
        data: {
          ...nullNameJob,
          triggerTimeStamp: '08:30',
        },
      });

    const pinia = createPinia();
    setActivePinia(pinia);

    const authStore = useAuthStore();
    authStore.setUser({
      uuid: 'u-1',
      userName: 'Tyler',
      email: 'tyler@example.com',
      subscriptionPlan: 'Pro',
    });

    const router = createAppRouter(createMemoryHistory());
    await router.push('/dashboard/digest');
    await router.isReady();

    const wrapper = mount(App, {
      global: {
        plugins: [pinia, createVuetifyInstance(), router],
      },
    });
    await flushPromises();

    const digestStore = useDigestDraftStore();

    // Loads null displayName without TypeError and evaluates isDirty safely
    expect(digestStore.draftJob?.displayName).toBeNull();
    expect(digestStore.isDirty).toBe(false);

    // EmailPreviewCard renders fallback subject cleanly
    expect(wrapper.find('[data-testid="preview-subject"]').text()).toContain(
      'Daily Market Digest',
    );

    // Mutate time slot while displayName remains null, switch to ConfirmPanel
    digestStore.setTimeSlot('08:30');
    expect(digestStore.isDirty).toBe(true);

    await wrapper.find('[data-testid="panel-tab-confirm"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="confirm-panel"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="confirm-diff-list"]').text()).toContain(
      '08:00 ET → 08:30 ET',
    );

    // Save cleanly via Confirm button
    await wrapper.find('[data-testid="confirm-save-btn"]').trigger('click');
    await flushPromises();

    expect(updateSpy).toHaveBeenCalledWith(
      'job-null-name',
      expect.objectContaining({
        triggerTimeStamp: '08:30',
        displayName: null,
        isEnabled: true,
      }),
    );
    expect(digestStore.isDirty).toBe(false);

    wrapper.unmount();
  });

  it('redirects to /401 when a mid-session catalog or jobs fetch returns 401', async () => {
    vi.spyOn(catalogService, 'getServices').mockResolvedValue({
      success: true,
      data: MOCK_SERVICES,
    });
    vi.spyOn(catalogService, 'getDataSources').mockResolvedValue({
      success: true,
      data: MOCK_DATASOURCES,
    });
    vi.spyOn(catalogService, 'getCompatibilityMap').mockResolvedValue({
      success: true,
      data: MOCK_COMPATIBILITY,
    });
    vi.spyOn(catalogService, 'getValidSlots').mockResolvedValue({
      success: true,
      data: { validSlots: ['08:00'] },
    });
    vi.spyOn(digestConfigService, 'getJobs').mockResolvedValue({
      success: false,
      errorMessage: 'Authentication required. Please sign in to continue.',
      type: 401,
    });

    const pinia = createPinia();
    setActivePinia(pinia);

    const authStore = useAuthStore();
    authStore.setUser({
      uuid: 'u-1',
      userName: 'Tyler',
      email: 'tyler@example.com',
      subscriptionPlan: 'Pro',
    });

    const router = createAppRouter(createMemoryHistory());
    await router.push('/dashboard/digest');
    await router.isReady();

    const wrapper = mount(App, {
      global: {
        plugins: [pinia, createVuetifyInstance(), router],
      },
    });

    await vi.waitFor(() => {
      expect(router.currentRoute.value.path).toBe('/401');
    });
    await flushPromises();

    wrapper.unmount();
  });
});
