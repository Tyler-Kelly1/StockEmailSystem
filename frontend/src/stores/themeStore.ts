import { computed, ref } from 'vue';
import { defineStore } from 'pinia';

export type StockThemeName = 'stockLight' | 'stockDark';

/**
 * Strictly in-memory theme state (no browser web storage persistence).
 */
export const useThemeStore = defineStore('theme', () => {
  const currentTheme = ref<StockThemeName>('stockLight');

  const isDark = computed(() => currentTheme.value === 'stockDark');

  function toggleTheme(): StockThemeName {
    currentTheme.value =
      currentTheme.value === 'stockLight' ? 'stockDark' : 'stockLight';
    return currentTheme.value;
  }

  function setTheme(name: StockThemeName): void {
    currentTheme.value = name;
  }

  return {
    currentTheme,
    isDark,
    toggleTheme,
    setTheme,
  };
});
