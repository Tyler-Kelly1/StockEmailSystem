<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { onBeforeRouteLeave, useRouter, type RouteLocationRaw } from 'vue-router';
import AppShellHeader from '@/components/AppShellHeader.vue';
import TimeSlotPanel from '@/components/TimeSlotPanel.vue';
import ServiceSelectorPanel from '@/components/ServiceSelectorPanel.vue';
import DataSourceSelectorPanel from '@/components/DataSourceSelectorPanel.vue';
import ConfirmPanel from '@/components/ConfirmPanel.vue';
import EmailPreviewCard from '@/components/EmailPreviewCard.vue';
import UnsavedChangesDialog from '@/components/UnsavedChangesDialog.vue';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';

export type DigestPanelStep = 'slots' | 'services' | 'sources' | 'confirm';

const router = useRouter();
const catalogStore = useCatalogStore();
const digestDraftStore = useDigestDraftStore();

const activePanel = ref<DigestPanelStep>('services');
const showUnsavedDialog = ref(false);
const pendingRouteTarget = ref<RouteLocationRaw | null>(null);
const pendingJobSwitchId = ref<string | null>(null);
const allowNextLeave = ref(false);

const panels: ReadonlyArray<{
  key: DigestPanelStep;
  label: string;
  icon: string;
}> = [
  { key: 'slots', label: 'Time Slots', icon: 'mdi-clock-outline' },
  { key: 'services', label: 'Services', icon: 'mdi-tag-multiple-outline' },
  { key: 'sources', label: 'Data Sources', icon: 'mdi-database-outline' },
  { key: 'confirm', label: 'Confirm', icon: 'mdi-check-circle-outline' },
];

const isBootLoading = computed(
  () => catalogStore.isLoading || digestDraftStore.isLoading,
);

const snackbarOpen = computed({
  get: () => digestDraftStore.notification !== null,
  set: (val: boolean) => {
    if (!val) {
      digestDraftStore.clearNotification();
    }
  },
});

function handleBeforeUnload(event: BeforeUnloadEvent): void {
  if (digestDraftStore.isDirty) {
    event.preventDefault();
    event.returnValue = '';
  }
}

onMounted(async () => {
  window.addEventListener('beforeunload', handleBeforeUnload);

  const [catalogRes, jobsRes] = await Promise.all([
    catalogStore.loadCatalog(),
    digestDraftStore.loadJobs(),
  ]);

  if (
    (!catalogRes.success && catalogRes.type === 401) ||
    (!jobsRes.success && jobsRes.type === 401)
  ) {
    await router.push('/401');
    return;
  }

  if (
    (!catalogRes.success && (catalogRes.type === 0 || catalogRes.type >= 500)) ||
    (!jobsRes.success && (jobsRes.type === 0 || jobsRes.type >= 500))
  ) {
    await router.push({ path: '/500', query: { from: '/dashboard/digest' } });
    return;
  }

  // If the user has no schedules yet, start them on Time Slot Manager
  if (digestDraftStore.jobs.length === 0) {
    activePanel.value = 'slots';
  }
});

onBeforeUnmount(() => {
  window.removeEventListener('beforeunload', handleBeforeUnload);
});

onBeforeRouteLeave((to) => {
  if (allowNextLeave.value || !digestDraftStore.isDirty) {
    allowNextLeave.value = false;
    return true;
  }

  pendingRouteTarget.value = to.fullPath;
  pendingJobSwitchId.value = null;
  showUnsavedDialog.value = true;
  return false;
});

function handleRequestJobSwitch(jobId: string): void {
  pendingJobSwitchId.value = jobId;
  pendingRouteTarget.value = null;
  showUnsavedDialog.value = true;
}

async function handleConfirmDiscard(): Promise<void> {
  digestDraftStore.discardDraft();

  if (pendingJobSwitchId.value) {
    const targetJob = pendingJobSwitchId.value;
    pendingJobSwitchId.value = null;
    digestDraftStore.selectJob(targetJob);
    return;
  }

  if (pendingRouteTarget.value) {
    const destination = pendingRouteTarget.value;
    pendingRouteTarget.value = null;
    allowNextLeave.value = true;
    await router.push(destination);
  }
}

function handleCancelDiscard(): void {
  pendingRouteTarget.value = null;
  pendingJobSwitchId.value = null;
}
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column" data-testid="configure-digest-view">
    <AppShellHeader :show-nav="true" />

    <v-container fluid class="px-4 px-md-8 py-6 flex-grow-1">
      <v-progress-linear
        v-if="isBootLoading"
        indeterminate
        color="primaryContainer"
        class="mb-4 rounded"
      />

      <v-row class="align-stretch">
        <!-- Left Column: In-View Panel Switcher (#CAC4D0 NeutralVariant80 card matching UpdateServices.png) -->
        <v-col cols="12" md="6">
          <v-card class="ses-left-panel pa-5 h-100 d-flex flex-column ga-4" elevation="2">
            <!-- Active Schedule Summary Bar -->
            <div class="d-flex flex-wrap align-center justify-space-between ga-2">
              <div class="d-flex align-center ga-2">
                <v-chip
                  v-if="digestDraftStore.draftJob"
                  size="small"
                  color="primary"
                  variant="flat"
                  class="font-weight-bold"
                >
                  {{ digestDraftStore.draftJob.triggerTimeStamp }} ET
                </v-chip>
                <span class="ses-panel-subtext text-subtitle-2 font-weight-bold">
                  {{
                    (digestDraftStore.draftJob?.displayName ?? '').trim() ||
                    'Configure Daily Digest'
                  }}
                </span>
              </div>

              <v-chip
                v-if="digestDraftStore.isDirty"
                size="x-small"
                color="warning"
                variant="flat"
                prepend-icon="mdi-pencil-outline"
                data-testid="unsaved-indicator-chip"
              >
                Unsaved Draft
              </v-chip>
            </div>

            <!-- In-View Panel Switcher -->
            <div class="ses-panel-tabs d-flex flex-wrap ga-1" role="tablist">
              <v-btn
                v-for="panel in panels"
                :key="panel.key"
                :variant="activePanel === panel.key ? 'flat' : 'text'"
                :color="activePanel === panel.key ? 'primary' : 'secondary'"
                :prepend-icon="panel.icon"
                size="small"
                class="flex-grow-1"
                :data-testid="`panel-tab-${panel.key}`"
                @click="activePanel = panel.key"
              >
                {{ panel.label }}
              </v-btn>
            </div>

            <!-- Active Panel Content -->
            <div class="flex-grow-1">
              <TimeSlotPanel
                v-if="activePanel === 'slots'"
                @next="activePanel = 'services'"
                @request-job-switch="handleRequestJobSwitch"
              />
              <ServiceSelectorPanel
                v-else-if="activePanel === 'services'"
                @back="activePanel = 'slots'"
                @next="activePanel = 'sources'"
              />
              <DataSourceSelectorPanel
                v-else-if="activePanel === 'sources'"
                @back="activePanel = 'services'"
                @next="activePanel = 'confirm'"
              />
              <ConfirmPanel
                v-else
                @back="activePanel = 'sources'"
              />
            </div>
          </v-card>
        </v-col>

        <!-- Right Column: Frosted Glass Email Preview Card + Inner #FFFFFF Sheet -->
        <v-col cols="12" md="6">
          <EmailPreviewCard :draft-job="digestDraftStore.draftJob" />
        </v-col>
      </v-row>
    </v-container>

    <!-- Unsaved Changes Guard Dialog -->
    <UnsavedChangesDialog
      v-model="showUnsavedDialog"
      @confirm="handleConfirmDiscard"
      @cancel="handleCancelDiscard"
    />

    <!-- Status & Rollback Notification Snackbar -->
    <v-snackbar
      v-model="snackbarOpen"
      :color="digestDraftStore.notification?.color ?? 'info'"
      timeout="4500"
      location="bottom right"
      data-testid="digest-snackbar"
    >
      {{ digestDraftStore.notification?.message }}
      <template #actions>
        <v-btn variant="text" @click="digestDraftStore.clearNotification()">
          Close
        </v-btn>
      </template>
    </v-snackbar>
  </div>
</template>
