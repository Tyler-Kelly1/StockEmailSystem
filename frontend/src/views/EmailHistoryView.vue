<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import AppShellHeader from '@/components/AppShellHeader.vue';
import {
  createEmptyEmailHistory,
  emailHistoryService,
} from '@/services/emailHistoryService';
import type { EmailHistoryResponse } from '@/types/history';

const router = useRouter();
const isLoading = ref(false);
const errorMessage = ref<string | null>(null);
const history = ref<EmailHistoryResponse>(createEmptyEmailHistory());

const headers = [
  { title: 'ET Date', key: 'etDate' },
  { title: 'Time Slot', key: 'timeSlot' },
  { title: 'Subject', key: 'subject' },
  { title: 'Services', key: 'serviceCount' },
  { title: 'Status', key: 'status' },
  { title: 'Delivered (UTC)', key: 'sentAtUtc' },
];

function formatDate(utc: string | null): string {
  if (!utc) {
    return '—';
  }
  const parsed = new Date(utc);
  return Number.isNaN(parsed.getTime()) ? utc : parsed.toLocaleString();
}

onMounted(async () => {
  isLoading.value = true;
  errorMessage.value = null;
  try {
    const res = await emailHistoryService.getHistory();
    if (!res.success) {
      if (res.type === 0 || res.type >= 500) {
        await router.push({ path: '/500', query: { from: '/dashboard/history' } });
        return;
      }
      if (res.type === 401) {
        await router.push('/401');
        return;
      }
      errorMessage.value = res.errorMessage;
      return;
    }

    history.value = res.data;
  } finally {
    isLoading.value = false;
  }
});
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column">
    <AppShellHeader :show-nav="true" />

    <v-container class="py-8 flex-grow-1">
      <div class="d-flex flex-wrap align-center justify-space-between ga-2 mb-6">
        <div>
          <h2 class="ses-brand-title text-h5 mb-1">Email History &amp; Stats</h2>
          <p class="ses-brand-subtitle text-body-2 mb-0">
            Track delivered daily market digests and service coverage over time.
          </p>
        </div>
        <v-btn to="/dashboard" variant="outlined" color="white" prepend-icon="mdi-arrow-left" size="small">
          Back to Dashboard
        </v-btn>
      </div>

      <v-alert
        v-if="errorMessage"
        type="error"
        variant="tonal"
        class="mb-5 bg-surfaceContainerLowest"
      >
        {{ errorMessage }}
      </v-alert>

      <v-row class="mb-5">
        <v-col cols="12" sm="6">
          <v-card class="pa-5" color="surfaceContainerLowest">
            <div class="text-caption text-medium-emphasis mb-1">
              Total Digests Sent
            </div>
            <div class="text-h4 font-weight-bold text-primary" data-testid="history-total-sent">
              {{ history.stats.totalSent }}
            </div>
          </v-card>
        </v-col>
        <v-col cols="12" sm="6">
          <v-card class="pa-5" color="surfaceContainerLowest">
            <div class="text-caption text-medium-emphasis mb-1">
              Last Delivered
            </div>
            <div class="text-h6 font-weight-bold" data-testid="history-last-sent">
              {{ formatDate(history.stats.lastSentAtUtc) }}
            </div>
          </v-card>
        </v-col>
      </v-row>

      <v-card color="surfaceContainerLowest" class="pa-4">
        <v-data-table
          :headers="headers"
          :items="history.items"
          :loading="isLoading"
          class="ses-table"
          no-data-text="No emails delivered yet. Once your scheduled ET digests run, delivery logs will appear here."
          data-testid="email-history-table"
        >
          <template #item.status="{ item }">
            <v-chip
              size="small"
              :color="
                item.status === 'SENT'
                  ? item.isDegraded
                    ? 'warning'
                    : 'success'
                  : 'secondary'
              "
              variant="tonal"
            >
              {{ item.isDegraded ? `${item.status} (Degraded)` : item.status }}
            </v-chip>
          </template>
          <template #item.sentAtUtc="{ item }">
            {{ formatDate(item.sentAtUtc) }}
          </template>
        </v-data-table>
      </v-card>
    </v-container>
  </div>
</template>
