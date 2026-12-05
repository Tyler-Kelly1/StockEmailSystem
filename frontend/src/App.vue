<script setup lang="ts">
import { watchEffect } from 'vue';
import { useTheme } from 'vuetify';
import { useThemeStore } from '@/stores/themeStore';

const vuetifyTheme = useTheme();
const themeStore = useThemeStore();

watchEffect(() => {
  vuetifyTheme.change(themeStore.currentTheme);
});
</script>

<template>
  <v-app>
    <v-main>
      <RouterView />
    </v-main>
  </v-app>
</template>
