<script setup lang="ts">
import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import AppShellHeader from '@/components/AppShellHeader.vue';
import { useAuthStore } from '@/stores/authStore';

const route = useRoute();
const router = useRouter();
const authStore = useAuthStore();

const emailOrUserName = ref('');
const password = ref('');
const showPassword = ref(false);
const errorMessage = ref<string | null>(null);

async function handleSubmit(): Promise<void> {
  errorMessage.value = null;

  if (!emailOrUserName.value.trim() || !password.value) {
    errorMessage.value = 'Please enter both your email or username and password.';
    return;
  }

  const res = await authStore.login({
    emailOrUserName: emailOrUserName.value.trim(),
    password: password.value,
  });

  if (!res.success) {
    if (res.type === 0 || res.type >= 500) {
      await router.push({ path: '/500', query: { from: '/login' } });
      return;
    }
    errorMessage.value = res.errorMessage;
    return;
  }

  const redirect =
    typeof route.query.redirect === 'string' &&
    route.query.redirect.startsWith('/')
      ? route.query.redirect
      : '/dashboard';
  await router.push(redirect);
}
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column">
    <AppShellHeader :show-nav="true" />

    <v-container class="flex-grow-1 d-flex align-center justify-center py-10">
      <v-card class="pa-6 pa-md-8 w-100" max-width="460" color="surfaceContainerLowest">
        <div class="mb-6">
          <h2 class="text-h5 font-weight-bold mb-1">Welcome Back</h2>
          <p class="text-body-2 text-medium-emphasis mb-0">
            Sign in to manage your daily stock digests and schedules.
          </p>
        </div>

        <v-alert
          v-if="errorMessage"
          type="error"
          variant="tonal"
          density="comfortable"
          class="mb-4"
          data-testid="login-error-alert"
        >
          {{ errorMessage }}
        </v-alert>

        <v-form @submit.prevent="handleSubmit">
          <v-text-field
            v-model="emailOrUserName"
            label="Email or Username"
            autocomplete="username"
            prepend-inner-icon="mdi-account-outline"
            class="mb-3"
            data-testid="login-identifier-input"
          />

          <v-text-field
            v-model="password"
            :type="showPassword ? 'text' : 'password'"
            label="Password"
            autocomplete="current-password"
            prepend-inner-icon="mdi-lock-outline"
            :append-inner-icon="showPassword ? 'mdi-eye-off' : 'mdi-eye'"
            class="mb-4"
            data-testid="login-password-input"
            @click:append-inner="showPassword = !showPassword"
          />

          <v-btn
            type="submit"
            color="primary"
            variant="flat"
            block
            size="large"
            :loading="authStore.isLoading"
            data-testid="login-submit-btn"
          >
            Sign In
          </v-btn>
        </v-form>

        <v-divider class="my-5" />

        <div class="text-center text-body-2">
          New to Stock Email System?
          <RouterLink to="/signup" class="font-weight-bold text-primary">
            Create an account
          </RouterLink>
        </div>
      </v-card>
    </v-container>
  </div>
</template>
