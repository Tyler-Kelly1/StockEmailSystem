<script setup lang="ts">
import AppShellHeader from '@/components/AppShellHeader.vue';
import { useAuthStore } from '@/stores/authStore';

const authStore = useAuthStore();

const highlights = [
  {
    icon: 'mdi-clock-check-outline',
    title: '30-Minute ET Precision',
    description:
      'Schedule recurring daily digests on any 30-minute Eastern Time slot (00:00–23:30 ET), prepared 15 minutes ahead of release.',
  },
  {
    icon: 'mdi-database-check-outline',
    title: 'Legal Multi-Source Intelligence',
    description:
      'Combine Databento market prices, Apify social sentiment, and test feeds strictly validated against service compatibility rules.',
  },
  {
    icon: 'mdi-email-fast-outline',
    title: 'Live Modular Digest Preview',
    description:
      'Add ticker chips, customize sources, reorder sections, and inspect your email layout live before committing changes.',
  },
];
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column">
    <AppShellHeader :show-nav="true" />

    <v-container class="py-10 py-md-16 flex-grow-1 d-flex flex-column justify-center">
      <v-row align="center" justify="space-between" class="ga-y-8">
        <v-col cols="12" md="7">
          <v-chip
            color="primaryContainer"
            class="text-onPrimaryContainer font-weight-bold mb-4"
            prepend-icon="mdi-chart-timeline-variant"
          >
            Automated Daily Market Intelligence
          </v-chip>

          <h2 class="ses-brand-title text-h3 text-md-h2 mb-4">
            Your Personalized Stock Digest, Delivered on Your Schedule.
          </h2>

          <p class="ses-brand-subtitle text-body-1 text-md-h6 font-weight-regular mb-8">
            Build modular daily market, sentiment, and earnings summaries powered by verified data sources and delivered cleanly to your inbox in Eastern Time.
          </p>

          <div class="d-flex flex-wrap ga-3">
            <template v-if="authStore.isAuthenticated">
              <v-btn
                to="/dashboard"
                size="large"
                color="primaryContainer"
                class="text-onPrimaryContainer font-weight-bold"
                prepend-icon="mdi-view-dashboard-outline"
              >
                Open Account Dashboard
              </v-btn>
              <v-btn
                to="/dashboard/digest"
                size="large"
                variant="outlined"
                color="white"
                prepend-icon="mdi-email-edit-outline"
              >
                Configure Daily Digest
              </v-btn>
            </template>

            <template v-else>
              <v-btn
                to="/signup"
                size="large"
                color="primaryContainer"
                class="text-onPrimaryContainer font-weight-bold"
                prepend-icon="mdi-account-plus-outline"
                data-testid="hero-signup-btn"
              >
                Create Free Account
              </v-btn>
              <v-btn
                to="/login"
                size="large"
                variant="outlined"
                color="white"
                prepend-icon="mdi-login"
                data-testid="hero-login-btn"
              >
                Sign In
              </v-btn>
            </template>
          </div>
        </v-col>

        <v-col cols="12" md="5">
          <v-card class="ses-glass-card pa-6" elevation="0">
            <h3 class="text-h6 font-weight-bold text-white mb-4">
              Built for Focused Market Prep
            </h3>
            <div class="d-flex flex-column ga-4">
              <div
                v-for="item in highlights"
                :key="item.title"
                class="d-flex align-start ga-3"
              >
                <v-avatar color="primaryContainer" size="40" rounded="lg">
                  <v-icon :icon="item.icon" color="onPrimaryContainer" />
                </v-avatar>
                <div>
                  <div class="text-subtitle-2 font-weight-bold text-white">
                    {{ item.title }}
                  </div>
                  <div class="ses-brand-subtitle text-body-2">
                    {{ item.description }}
                  </div>
                </div>
              </div>
            </div>
          </v-card>
        </v-col>
      </v-row>
    </v-container>
  </div>
</template>
