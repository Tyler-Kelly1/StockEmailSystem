import '@mdi/font/css/materialdesignicons.css';
import 'vuetify/styles';
import { createVuetify, type ThemeDefinition } from 'vuetify';
import { aliases, mdi } from 'vuetify/iconsets/mdi';

export const stockLight: ThemeDefinition = {
  dark: false,
  colors: {
    background: '#FFF8F8',
    surface: '#FFF8F8',
    'surface-bright': '#FFFFFF',
    'surface-light': '#F3EBED',
    'surface-variant': '#E6E0E9',
    'on-surface-variant': '#514347',
    primary: '#7D5260',
    'on-primary': '#FFFFFF',
    primaryContainer: '#FFD8E4',
    onPrimaryContainer: '#31111D',
    secondary: '#625B71',
    'on-secondary': '#FFFFFF',
    secondaryContainer: '#E8DEF8',
    onSecondaryContainer: '#1D192B',
    tertiary: '#7A590C',
    'on-tertiary': '#FFFFFF',
    tertiaryContainer: '#FFDEA6',
    onTertiaryContainer: '#271900',
    surfaceContainerLowest: '#FFFFFF',
    surfaceContainerLow: '#F9F1F3',
    surfaceContainer: '#F3EBED',
    surfaceContainerHigh: '#EDE5E7',
    surfaceContainerHighest: '#E6E0E9',
    onSurface: '#201A1C',
    onSurfaceVariant: '#514347',
    outline: '#837377',
    outlineVariant: '#CAC4D0',
    error: '#BA1A1A',
    'on-error': '#FFFFFF',
    errorContainer: '#FFDAD6',
    onErrorContainer: '#410002',
    info: '#625B71',
    success: '#2E6B4E',
    warning: '#7A590C',
  },
};

export const stockDark: ThemeDefinition = {
  dark: true,
  colors: {
    background: '#181214',
    surface: '#181214',
    'surface-bright': '#2F282A',
    'surface-light': '#251E20',
    'surface-variant': '#3B3335',
    'on-surface-variant': '#CAC4D0',
    primary: '#EFB8C8',
    'on-primary': '#492532',
    primaryContainer: '#633B48',
    onPrimaryContainer: '#FFD8E4',
    secondary: '#CCC2DC',
    'on-secondary': '#332D41',
    secondaryContainer: '#4A4458',
    onSecondaryContainer: '#E8DEF8',
    tertiary: '#EFBD94',
    'on-tertiary': '#48290C',
    tertiaryContainer: '#633F1D',
    onTertiaryContainer: '#FFDEA6',
    surfaceContainerLowest: '#120D0F',
    surfaceContainerLow: '#201A1C',
    surfaceContainer: '#251E20',
    surfaceContainerHigh: '#2F282A',
    surfaceContainerHighest: '#3B3335',
    onSurface: '#ECE0E2',
    onSurfaceVariant: '#CAC4D0',
    outline: '#9D8D92',
    outlineVariant: '#514347',
    error: '#FFB4AB',
    'on-error': '#690005',
    errorContainer: '#93000A',
    onErrorContainer: '#FFDAD6',
    info: '#CCC2DC',
    success: '#7FD1A6',
    warning: '#EFBD94',
  },
};

export function createVuetifyInstance() {
  return createVuetify({
    theme: {
      defaultTheme: 'stockLight',
      themes: {
        stockLight,
        stockDark,
      },
    },
    icons: {
      defaultSet: 'mdi',
      aliases,
      sets: {
        mdi,
      },
    },
    defaults: {
      VBtn: {
        rounded: 'lg',
      },
      VCard: {
        rounded: 'lg',
      },
      VTextField: {
        variant: 'outlined',
        density: 'comfortable',
      },
      VSelect: {
        variant: 'outlined',
        density: 'comfortable',
      },
      VAutocomplete: {
        variant: 'filled',
        density: 'comfortable',
      },
    },
  });
}

const vuetify = createVuetifyInstance();

export default vuetify;
