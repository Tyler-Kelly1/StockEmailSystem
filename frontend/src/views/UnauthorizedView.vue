<script setup lang="ts">
import AppShellHeader from '@/components/AppShellHeader.vue';
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column" data-testid="unauthorized-view">
    <AppShellHeader :show-nav="false" />

    <v-container class="flex-grow-1 d-flex align-center justify-center py-10">
      <v-card class="pa-8 text-center" max-width="480" color="surfaceContainerLowest">
        <v-avatar color="primaryContainer" size="64" class="mb-4">
          <v-icon icon="mdi-lock-alert-outline" size="34" color="onPrimaryContainer" />
        </v-avatar>
        <h2 class="text-h5 font-weight-bold mb-2">401 — Sign In Required</h2>
        <p class="text-body-2 text-medium-emphasis mb-6">
          Your session has expired or you do not have permission to access this page. Please sign in to continue.
        </p>
        <div class="d-flex flex-wrap justify-center ga-3">
          <v-btn to="/login" color="primary" variant="flat" prepend-icon="mdi-login">
            Go to Login
          </v-btn>
          <v-btn to="/" variant="outlined" color="secondary">
            Return Home
          </v-btn>
        </div>
      </v-card>
    </v-container>
  </div>
</template>
