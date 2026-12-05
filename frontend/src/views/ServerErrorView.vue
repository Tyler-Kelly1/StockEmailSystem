<script setup lang="ts">
import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import AppShellHeader from '@/components/AppShellHeader.vue';
import { useAuthStore } from '@/stores/authStore';

const route = useRoute();
const router = useRouter();
const authStore = useAuthStore();

const isRetrying = ref(false);
const retryMessage = ref<string | null>(null);

async function handleRetry(): Promise<void> {
  isRetrying.value = true;
  retryMessage.value = null;

  try {
    authStore.resetAuthState();
    const res = await authStore.initAuth();

    if (res.success) {
      const from =
        typeof route.query.from === 'string' &&
        route.query.from.startsWith('/') &&
        route.query.from !== '/500' &&
        route.query.from !== '/401'
          ? route.query.from
          : '/dashboard';
      await router.push(from);
      return;
    }

    if (res.type === 401) {
      await router.push('/login');
      return;
    }

    retryMessage.value = res.errorMessage;
  } finally {
    isRetrying.value = false;
  }
}
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column" data-testid="server-error-view">
    <AppShellHeader :show-nav="false" />

    <v-container class="flex-grow-1 d-flex align-center justify-center py-10">
      <v-card class="pa-8 text-center" max-width="500" color="surfaceContainerLowest">
        <v-avatar color="errorContainer" size="64" class="mb-4">
          <v-icon icon="mdi-server-network-off" size="34" color="onErrorContainer" />
        </v-avatar>
        <h2 class="text-h5 font-weight-bold mb-2">500 — Service Temporarily Unavailable</h2>
        <p class="text-body-2 text-medium-emphasis mb-4">
          We could not reach the Stock Email System server or verify your session. Your credentials have not been cleared — please retry in a moment.
        </p>

        <v-alert
          v-if="retryMessage || authStore.initErrorMessage"
          type="error"
          variant="tonal"
          density="compact"
          class="mb-5 text-left"
          data-testid="server-error-message"
        >
          {{ retryMessage || authStore.initErrorMessage }}
        </v-alert>

        <div class="d-flex flex-wrap justify-center ga-3">
          <v-btn
            color="primary"
            variant="flat"
            prepend-icon="mdi-refresh"
            :loading="isRetrying"
            data-testid="server-error-retry-btn"
            @click="handleRetry"
          >
            Retry Connection
          </v-btn>
          <v-btn to="/" variant="outlined" color="secondary">
            Return Home
          </v-btn>
        </div>
      </v-card>
    </v-container>
  </div>
</template>
