<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import AppShellHeader from '@/components/AppShellHeader.vue';
import { useAuthStore } from '@/stores/authStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';
import { emailHistoryService } from '@/services/emailHistoryService';
import type { EmailHistoryStatsDto } from '@/types/history';

const router = useRouter();
const authStore = useAuthStore();
const digestDraftStore = useDigestDraftStore();

const historyStats = ref<EmailHistoryStatsDto>({
  totalSent: 0,
  lastSentAtUtc: null,
});

onMounted(async () => {
  const [jobsRes, historyRes] = await Promise.all([
    digestDraftStore.loadJobs(),
    emailHistoryService.getHistory(),
  ]);

  if (
    (!jobsRes.success && jobsRes.type === 401) ||
    (!historyRes.success && historyRes.type === 401)
  ) {
    await router.push('/401');
    return;
  }

  if (!jobsRes.success && (jobsRes.type === 0 || jobsRes.type >= 500)) {
    await router.push({ path: '/500', query: { from: '/dashboard' } });
    return;
  }

  if (historyRes.success) {
    historyStats.value = historyRes.data.stats;
  }
});
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column">
    <AppShellHeader :show-nav="true" />

    <v-container class="py-8 flex-grow-1">
      <div class="mb-6">
        <h2 class="ses-brand-title text-h5 mb-1">Account Dashboard</h2>
        <p class="ses-brand-subtitle text-body-2 mb-0">
          Configure daily digest schedules, review delivery statistics, or manage your subscriber profile.
        </p>
      </div>

      <v-row class="ga-y-4">
        <!-- Configure Daily Digest Card -->
        <v-col cols="12" md="4">
          <v-card class="pa-5 h-100 d-flex flex-column justify-space-between" color="surfaceContainerLowest">
            <div>
              <div class="d-flex align-center justify-space-between mb-3">
                <v-avatar color="primaryContainer" size="44" rounded="lg">
                  <v-icon icon="mdi-email-edit-outline" color="onPrimaryContainer" />
                </v-avatar>
                <v-chip size="small" color="primaryContainer" class="text-onPrimaryContainer font-weight-bold">
                  {{ digestDraftStore.jobs.length }}
                  {{ digestDraftStore.jobs.length === 1 ? 'Schedule' : 'Schedules' }}
                </v-chip>
              </div>
              <h3 class="text-h6 font-weight-bold mb-2">
                Configure Daily Digest
              </h3>
              <p class="text-body-2 text-medium-emphasis mb-4">
                Select 30-minute ET delivery slots, pick ticker services, choose compatible data sources, and preview your email live.
              </p>
            </div>
            <v-btn
              to="/dashboard/digest"
              color="primary"
              variant="flat"
              append-icon="mdi-arrow-right"
              block
              data-testid="dashboard-configure-digest-btn"
            >
              Open Digest Editor
            </v-btn>
          </v-card>
        </v-col>

        <!-- Email History / Stats Card -->
        <v-col cols="12" md="4">
          <v-card class="pa-5 h-100 d-flex flex-column justify-space-between" color="surfaceContainerLowest">
            <div>
              <div class="d-flex align-center justify-space-between mb-3">
                <v-avatar color="secondaryContainer" size="44" rounded="lg">
                  <v-icon icon="mdi-chart-box-outline" color="onSecondaryContainer" />
                </v-avatar>
                <v-chip size="small" color="secondaryContainer" class="text-onSecondaryContainer font-weight-bold">
                  {{ historyStats.totalSent }} Sent
                </v-chip>
              </div>
              <h3 class="text-h6 font-weight-bold mb-2">
                Email History &amp; Stats
              </h3>
              <p class="text-body-2 text-medium-emphasis mb-4">
                Inspect delivered digest runs, service counts, and delivery status history.
              </p>
            </div>
            <v-btn
              to="/dashboard/history"
              color="secondary"
              variant="tonal"
              append-icon="mdi-arrow-right"
              block
              data-testid="dashboard-history-btn"
            >
              View Email History
            </v-btn>
          </v-card>
        </v-col>

        <!-- Account Manager Card -->
        <v-col cols="12" md="4">
          <v-card class="pa-5 h-100 d-flex flex-column justify-space-between" color="surfaceContainerLowest">
            <div>
              <div class="d-flex align-center justify-space-between mb-3">
                <v-avatar color="tertiaryContainer" size="44" rounded="lg">
                  <v-icon icon="mdi-account-cog-outline" color="onTertiaryContainer" />
                </v-avatar>
                <v-chip size="small" color="tertiaryContainer" class="text-onTertiaryContainer font-weight-bold">
                  {{ authStore.user?.subscriptionPlan ?? 'Free' }} Plan
                </v-chip>
              </div>
              <h3 class="text-h6 font-weight-bold mb-2">
                Account Manager
              </h3>
              <p class="text-body-2 text-medium-emphasis mb-4">
                Update your subscriber email ({{ authStore.user?.email }}), password, or subscription tier.
              </p>
            </div>
            <v-btn
              to="/dashboard/account"
              color="primary"
              variant="outlined"
              append-icon="mdi-arrow-right"
              block
              data-testid="dashboard-account-btn"
            >
              Manage Account
            </v-btn>
          </v-card>
        </v-col>
      </v-row>

      <!-- Active Schedules Summary -->
      <v-card class="mt-6 pa-5" color="surfaceContainerLowest">
        <div class="d-flex flex-wrap align-center justify-space-between ga-2 mb-3">
          <h3 class="text-subtitle-1 font-weight-bold mb-0">
            Your Scheduled ET Digest Slots
          </h3>
          <v-btn
            to="/dashboard/digest"
            size="small"
            variant="text"
            color="primary"
            prepend-icon="mdi-pencil-outline"
          >
            Edit Schedules
          </v-btn>
        </div>

        <v-progress-linear
          v-if="digestDraftStore.isLoading"
          indeterminate
          color="primary"
          class="mb-3"
        />

        <div
          v-else-if="digestDraftStore.jobs.length === 0"
          class="text-body-2 text-medium-emphasis py-3"
        >
          No schedules configured yet. Open the Digest Editor to add your first 30-minute ET digest slot.
        </div>

        <v-row v-else dense>
          <v-col
            v-for="job in digestDraftStore.jobs"
            :key="job.jobId"
            cols="12"
            sm="6"
            md="4"
          >
            <v-sheet class="pa-3 rounded-lg" color="surfaceContainerLow" border>
              <div class="d-flex align-center justify-space-between mb-1">
                <span class="text-subtitle-2 font-weight-bold">
                  {{ job.displayName || 'Daily Digest' }}
                </span>
                <v-chip size="x-small" color="primary" variant="flat">
                  {{ job.triggerTimeStamp }} ET
                </v-chip>
              </div>
              <div class="text-caption text-medium-emphasis">
                {{ job.selectedServices.length }} service(s) ·
                {{ job.isEnabled ? 'Enabled' : 'Paused' }}
              </div>
            </v-sheet>
          </v-col>
        </v-row>
      </v-card>
    </v-container>
  </div>
</template>
