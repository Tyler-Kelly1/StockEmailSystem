<script setup lang="ts">
import { ref } from 'vue';
import { useRouter } from 'vue-router';
import AppShellHeader from '@/components/AppShellHeader.vue';
import { useAuthStore } from '@/stores/authStore';

const router = useRouter();
const authStore = useAuthStore();

const userName = ref('');
const email = ref('');
const password = ref('');
const confirmPassword = ref('');
const showPassword = ref(false);
const errorMessage = ref<string | null>(null);

async function handleSubmit(): Promise<void> {
  errorMessage.value = null;

  if (!userName.value.trim() || !email.value.trim() || !password.value) {
    errorMessage.value = 'Please fill out all required fields.';
    return;
  }

  if (password.value !== confirmPassword.value) {
    errorMessage.value = 'Passwords do not match.';
    return;
  }

  if (password.value.length < 8) {
    errorMessage.value = 'Password must be at least 8 characters long.';
    return;
  }

  const res = await authStore.register({
    userName: userName.value.trim(),
    email: email.value.trim(),
    password: password.value,
  });

  if (!res.success) {
    if (res.type === 0 || res.type >= 500) {
      await router.push({ path: '/500', query: { from: '/signup' } });
      return;
    }
    errorMessage.value = res.errorMessage;
    return;
  }

  await router.push('/dashboard');
}
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column">
    <AppShellHeader :show-nav="true" />

    <v-container class="flex-grow-1 d-flex align-center justify-center py-10">
      <v-card class="pa-6 pa-md-8 w-100" max-width="480" color="surfaceContainerLowest">
        <div class="mb-6">
          <h2 class="text-h5 font-weight-bold mb-1">Create Subscriber Account</h2>
          <p class="text-body-2 text-medium-emphasis mb-0">
            Configure custom daily market emails delivered in Eastern Time.
          </p>
        </div>

        <v-alert
          v-if="errorMessage"
          type="error"
          variant="tonal"
          density="comfortable"
          class="mb-4"
          data-testid="signup-error-alert"
        >
          {{ errorMessage }}
        </v-alert>

        <v-form @submit.prevent="handleSubmit">
          <v-text-field
            v-model="userName"
            label="Username"
            autocomplete="username"
            prepend-inner-icon="mdi-account-outline"
            class="mb-3"
            data-testid="signup-username-input"
          />

          <v-text-field
            v-model="email"
            type="email"
            label="Email Address"
            autocomplete="email"
            prepend-inner-icon="mdi-email-outline"
            class="mb-3"
            data-testid="signup-email-input"
          />

          <v-text-field
            v-model="password"
            :type="showPassword ? 'text' : 'password'"
            label="Password"
            autocomplete="new-password"
            prepend-inner-icon="mdi-lock-outline"
            :append-inner-icon="showPassword ? 'mdi-eye-off' : 'mdi-eye'"
            hint="Use at least 8 characters with letters and numbers"
            persistent-hint
            class="mb-3"
            data-testid="signup-password-input"
            @click:append-inner="showPassword = !showPassword"
          />

          <v-text-field
            v-model="confirmPassword"
            :type="showPassword ? 'text' : 'password'"
            label="Confirm Password"
            autocomplete="new-password"
            prepend-inner-icon="mdi-lock-check-outline"
            class="mb-5"
            data-testid="signup-confirm-password-input"
          />

          <v-btn
            type="submit"
            color="primary"
            variant="flat"
            block
            size="large"
            :loading="authStore.isLoading"
            data-testid="signup-submit-btn"
          >
            Create Account
          </v-btn>
        </v-form>

        <v-divider class="my-5" />

        <div class="text-center text-body-2">
          Already have an account?
          <RouterLink to="/login" class="font-weight-bold text-primary">
            Sign in
          </RouterLink>
        </div>
      </v-card>
    </v-container>
  </div>
</template>
