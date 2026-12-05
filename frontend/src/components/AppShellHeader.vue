<script setup lang="ts">
import { computed } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { useTheme } from 'vuetify';
import { useAuthStore } from '@/stores/authStore';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';
import { useThemeStore } from '@/stores/themeStore';

const props = withDefaults(
  defineProps<{
    showNav?: boolean;
  }>(),
  {
    showNav: true,
  },
);

const route = useRoute();
const router = useRouter();
const vuetifyTheme = useTheme();
const authStore = useAuthStore();
const catalogStore = useCatalogStore();
const digestDraftStore = useDigestDraftStore();
const themeStore = useThemeStore();

const greetingText = computed(() =>
  authStore.user ? `Hello, ${authStore.user.userName}` : '',
);

const navItems = [
  { label: 'Dashboard', to: '/dashboard', icon: 'mdi-view-dashboard-outline' },
  { label: 'Configure Digest', to: '/dashboard/digest', icon: 'mdi-email-edit-outline' },
  { label: 'Email History', to: '/dashboard/history', icon: 'mdi-history' },
  { label: 'Account', to: '/dashboard/account', icon: 'mdi-account-cog-outline' },
];

function handleToggleTheme(): void {
  const next = themeStore.toggleTheme();
  vuetifyTheme.change(next);
}

async function handleLogout(): Promise<void> {
  await authStore.logout();
  catalogStore.reset();
  digestDraftStore.reset();
  await router.push('/login');
}
</script>

<template>
  <header class="ses-brand-header px-4 px-md-8 pt-5 pb-4">
    <div class="d-flex flex-wrap align-center justify-space-between ga-4">
      <div>
        <RouterLink
          :to="authStore.isAuthenticated ? '/dashboard' : '/'"
          class="text-decoration-none"
        >
          <h1 class="ses-brand-title text-h4 text-md-h3">
            Stock Email System
          </h1>
        </RouterLink>
        <p
          v-if="greetingText"
          class="ses-brand-greeting text-h6 mt-1 mb-0"
          data-testid="user-greeting"
        >
          {{ greetingText }}
        </p>
      </div>

      <div class="d-flex flex-wrap align-center ga-2">
        <template v-if="props.showNav && authStore.isAuthenticated">
          <v-btn
            v-for="item in navItems"
            :key="item.to"
            :to="item.to"
            :prepend-icon="item.icon"
            :variant="route.path === item.to ? 'flat' : 'text'"
            :color="route.path === item.to ? 'primaryContainer' : undefined"
            :class="route.path === item.to ? 'text-onPrimaryContainer' : 'text-white'"
            size="small"
          >
            {{ item.label }}
          </v-btn>
        </template>

        <v-btn
          :icon="themeStore.isDark ? 'mdi-weather-sunny' : 'mdi-weather-night'"
          variant="text"
          color="white"
          :aria-label="themeStore.isDark ? 'Switch to light theme' : 'Switch to dark theme'"
          data-testid="theme-toggle-btn"
          @click="handleToggleTheme"
        />

        <v-btn
          v-if="authStore.isAuthenticated"
          variant="outlined"
          color="white"
          size="small"
          prepend-icon="mdi-logout"
          :loading="authStore.isLoading"
          data-testid="logout-btn"
          @click="handleLogout"
        >
          Sign Out
        </v-btn>
        <template v-else-if="props.showNav">
          <v-btn variant="text" color="white" size="small" to="/login">
            Login
          </v-btn>
          <v-btn
            variant="flat"
            color="primaryContainer"
            class="text-onPrimaryContainer"
            size="small"
            to="/signup"
          >
            Sign Up
          </v-btn>
        </template>
      </div>
    </div>

    <v-divider class="ses-brand-divider mt-4" />
  </header>
</template>
