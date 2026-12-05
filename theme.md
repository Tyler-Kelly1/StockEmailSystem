# StockEmailSystem — Material 3 Theme & Color Scheme

**Source Mocks:** [UpdateServices.png](./UI_Mocks/UpdateServices.png) · [UpdateServices.fig](./UI_Mocks/UpdateServices.fig)

This document defines the **Material Design 3 (M3)** color scheme, token mapping, component styling, and accessibility guidance derived from the `UpdateServices` UI mock.

---

## 1. Observed Mock Palette & Material 3 Baseline Origin

The `UpdateServices` mock (`412×272` preview frame) is built directly from the **Material 3 Baseline Design Kit**, specifically drawing from its **Tertiary (Mauve / Rose)** and **Neutral-Variant** tonal palettes alongside a translucent glass surface and a Figma wireframe placeholder.

| UI Element in Mock | Sampled Hex | RGB | Material 3 Baseline Token & Tone |
| :--- | :--- | :--- | :--- |
| **Page Background** | `#7D5260` | `rgb(125, 82, 96)` | `tertiary` (Light) — **Tertiary Tone 40** |
| **App Title** (`Stock Email System`) | `#31111D` | `rgb(49, 17, 29)` | `onTertiaryContainer` (Light) — **Tertiary Tone 10** |
| **User Greeting** (`Hello, $username`) | `#EFB8C8` | `rgb(239, 184, 200)` | `tertiary` (Dark) — **Tertiary Tone 80** |
| **Header Divider** (`1px` rule) | `#633B48` | `rgb(99, 59, 72)` | `tertiaryContainer` (Dark) — **Tertiary Tone 30** |
| **Left Card** (`Select Services` panel) | `#CAC4D0` | `rgb(202, 196, 208)` | `outlineVariant` (Light) / `onSurfaceVariant` (Dark) — **Neutral-Variant Tone 80** |
| **Left Card Heading** (`Select Services`) | `#633B48` *(anti-aliased ~`#704C59`)* | `rgb(99, 59, 72)` | `tertiaryContainer` (Dark) — **Tertiary Tone 30** |
| **Autocomplete Box** (placeholder fill) | `#D9D9D9` | `rgb(217, 217, 217)` | *Non-M3 Figma default wireframe gray* (replace in production; see Section 4) |
| **Email Preview Card** (fill) | `#926E7C` | `rgb(146, 110, 124)` | Translucent light overlay (~16% white / ~20% `#E6E0E9` over `#7D5260`) |
| **Email Preview Card** (border highlight) | `#AE8A97` → `#BD99A7` | — | Subtle vertical gradient stroke on translucent card |
| **Email Preview Heading & Placeholder Text** | `#FFFFFF` | `rgb(255, 255, 255)` | `onPrimary` / `onTertiary` (Light) — **Tone 100** |

---

## 2. Proper Material 3 Color Scheme

In the mock, the Mauve/Rose **Tertiary** palette (`#7D5260`) serves as the primary brand color of the application, while Light and Dark M3 Baseline tokens are mixed on a `#7D5260` canvas.

For a compliant Material 3 implementation, two synchronized views are provided below:
1. **StockEmailSystem Brand Scheme (Mauve/Rose `#7D5260` as Brand Seed)** — promotes the mock's `#7D5260` Mauve/Rose identity into proper semantic M3 roles (`primary`, `surface`, `surfaceContainer*`, `onSurface`, `outlineVariant`).
2. **Material 3 Baseline Reference** — preserves the exact Baseline Figma library palette (`#6750A4` Primary / `#7D5260` Tertiary) if continuing to compose directly with the official M3 Figma kit.

### 2.1 Brand-Mapped Material 3 Color Scheme (Seed: `#7D5260`)

Using `#7D5260` as the core Mauve/Rose brand hue gives every surface, chip, divider, and text role a valid semantic M3 token with guaranteed contrast pairings.

#### Light Scheme (Mauve Surface / High-Contrast Cards)

| M3 Semantic Role | Hex | Usage in `StockEmailSystem` |
| :--- | :--- | :--- |
| `primary` | `#7D5260` | Brand canvas header/accent, active CTA buttons, selected chip border/fill |
| `onPrimary` | `#FFFFFF` | Text and icons on `#7D5260` (`Email Preview` heading, primary button labels) |
| `primaryContainer` | `#FFD8E4` | Soft rose highlight, selected service chip container, active state pills |
| `onPrimaryContainer` | `#31111D` | Brand display title (`Stock Email System`) and selected chip labels |
| `secondary` | `#625B71` | Secondary actions (e.g., reset selection, test/preview toggle) |
| `onSecondary` | `#FFFFFF` | Icons/labels on secondary buttons |
| `secondaryContainer` | `#E8DEF8` | Unselected/hover filter chip backgrounds |
| `onSecondaryContainer` | `#1D192B` | Text inside secondary containers |
| `tertiary` | `#7A590C` | Financial/status accent (e.g., scheduled slot badges, ticker highlights) |
| `onTertiary` | `#FFFFFF` | Text on tertiary badges |
| `tertiaryContainer` | `#FFDEA6` | Warm amber callout / schedule notification container |
| `onTertiaryContainer` | `#271900` | Text inside warm callouts |
| `surface` | `#FFF8F8` | Default light page background (when not using the `#7D5260` brand canvas) |
| `surfaceContainerLowest` | `#FFFFFF` | Inner email HTML preview paper (`Email Preview` content area) |
| `surfaceContainerLow` | `#F9F1F3` | Subtle elevated panels |
| `surfaceContainer` | `#F3EBED` | Standard card surface |
| `surfaceContainerHigh` | `#EDE5E7` | Autocomplete dropdown menu / input field fill |
| `surfaceContainerHighest` | `#E6E0E9` | Replacement for `#D9D9D9` wireframe input box |
| `onSurface` | `#201A1C` | Primary body text inside cards and inputs |
| `onSurfaceVariant` | `#514347` | Field labels (`Select Services`), placeholder text, helper captions |
| `outline` | `#837377` | Outlined autocomplete text field border |
| `outlineVariant` | `#CAC4D0` | Card borders, left panel container tint (`#CAC4D0` from mock), dividers |
| `error` | `#BA1A1A` | Validation errors (e.g., illegal `user_selected_sources` combination) |
| `onError` | `#FFFFFF` | Text on error banners |
| `errorContainer` | `#FFDAD6` | Error alert background |
| `onErrorContainer` | `#410002` | Text inside error alerts |

#### Dark Scheme (Preserves the Mock's Moody Mauve Aesthetic)

| M3 Semantic Role | Hex | Usage in `StockEmailSystem` |
| :--- | :--- | :--- |
| `primary` | `#EFB8C8` | Greeting subtitle (`Hello, $username`), active toggles, focus rings |
| `onPrimary` | `#492532` | Text/icons on `#EFB8C8` primary actions |
| `primaryContainer` | `#633B48` | Header divider (`#633B48`), active chip container, pressed states |
| `onPrimaryContainer` | `#FFD8E4` | High-contrast labels on `#633B48` and `#7D5260` brand backgrounds |
| `secondary` | `#CCC2DC` | Secondary labels and inactive chip icons |
| `onSecondary` | `#332D41` | Text on secondary filled controls |
| `secondaryContainer` | `#4A4458` | Neutral dark chip/pill backgrounds |
| `onSecondaryContainer` | `#E8DEF8` | Chip text in dark mode |
| `tertiary` | `#EFBD94` | Warm highlight for ticker/schedule accents |
| `onTertiary` | `#48290C` | Text on warm tertiary accents |
| `surface` | `#181214` | Deep mauve-tinted dark background |
| `surfaceContainerLow` | `#201A1C` | Recessed containers |
| `surfaceContainer` | `#251E20` | Card surfaces |
| `surfaceContainerHigh` | `#2F282A` | Autocomplete input surface |
| `surfaceContainerHighest` | `#3B3335` | Elevated menus and autocomplete dropdowns |
| `onSurface` | `#ECE0E2` | Primary dark-mode text |
| `onSurfaceVariant` | `#CAC4D0` | Secondary labels and subtle icons |
| `outline` | `#9D8D92` | Input field borders |
| `outlineVariant` | `#514347` | Subtle dividers and card outlines |

---

### 2.2 Material 3 Baseline Kit Reference (Figma Sync)

Because `UpdateServices.fig` directly references the **M3 Baseline** palette where `#7D5260` is `tertiary`, the exact Baseline M3 tokens are listed here for reference in Figma:

| Role | Light Mode (Baseline) | Dark Mode (Baseline) | Used in `UpdateServices.png`? |
| :--- | :--- | :--- | :--- |
| `primary` | `#6750A4` | `#D0BCFF` | Not yet used in mock |
| `onPrimary` | `#FFFFFF` | `#381E72` | `#FFFFFF` used on headings/placeholder |
| `primaryContainer` | `#EADDFF` | `#4F378B` | — |
| `secondary` | `#625B71` | `#CCC2DC` | — |
| `secondaryContainer` | `#E8DEF8` | `#4A4458` | — |
| `tertiary` | **`#7D5260`** | **`#EFB8C8`** | **Yes** — Background (`#7D5260`) & Greeting (`#EFB8C8`) |
| `onTertiary` | **`#FFFFFF`** | `#492532` | **Yes** — `Email Preview` heading (`#FFFFFF`) |
| `tertiaryContainer` | `#FFD8E4` | **`#633B48`** | **Yes** — Divider (`#633B48`) & `Select Services` label |
| `onTertiaryContainer` | **`#31111D`** | `#FFD8E4` | **Yes** — `Stock Email System` title (`#31111D`) |
| `surface` | `#FEF7FF` | `#141218` | — |
| `onSurface` | `#1D1B20` | `#E6E0E9` | — |
| `onSurfaceVariant` | `#49454F` | **`#CAC4D0`** | **Yes** — Left card surface (`#CAC4D0`) |
| `outlineVariant` | **`#CAC4D0`** | `#49454F` | **Yes** — Left card surface (`#CAC4D0`) |

---

## 3. Component & Layout Specification

The mock uses a 2-column responsive workspace below a full-width header:

1. **Brand Canvas (`#7D5260`)**:
   - Uses the M3 Mauve/Rose `tertiary` (`#7D5260`) fill as the signature brand backdrop.
2. **Header Region**:
   - **Title (`Stock Email System`)**: M3 `Headline Large` / `Display Small` (`32px–36px`, SemiBold/Bold).
   - **Greeting (`Hello, $username`)**: M3 `Title Large` (`22px`, Bold) in `#EFB8C8` (`Tertiary80`).
   - **Divider**: `1px` solid rule in `#633B48` (`Tertiary30`).
3. **Left Column — `Select Services` Card**:
   - **Container**: Rounded corners (`12px`, M3 `Shape.Corner.Medium`), background `#CAC4D0` (`NeutralVariant80` in mock, or `surfaceContainerHigh` `#EDE5E7` in Light Mode).
   - **Section Label (`Select Services`)**: M3 `Title Medium` (`16px`, Regular/Medium) in `#633B48`.
   - **Autocomplete + Chips Control** *(replaces `#D9D9D9` wireframe box)*:
     - **Input Field**: M3 **Filled** or **Outlined Text Field** using `surfaceContainerHighest` (`#E6E0E9`) with `onSurface` (`#201A1C`) input text and `onSurfaceVariant` (`#514347`) placeholder text (e.g., `"Search services (e.g., NVDA_TICKER, MSFT_TICKER)..."`).
     - **Service Chips**: M3 **Input Chips** (`8px` corner radius, `32px` height) inside or beneath the input:
       - Background: `#FFD8E4` (`primaryContainer`) or `#E8DEF8` (`secondaryContainer`)
       - Label: `#31111D` (`onPrimaryContainer`), uppercase snake-case service IDs (`NVDA_TICKER`, `MSFT_TICKER`, `TEST_MOCK`)
       - Trailing close (`×`) icon in `#633B48`
4. **Right Column — `Email Preview` Card**:
   - **Container**: Rounded corners (`12px`, M3 `Shape.Corner.Medium`).
   - **Glass / Tinted Surface**: `rgba(255, 255, 255, 0.16)` over `#7D5260` (resolving visually to `#926E7C`), with `1px` border gradient from `rgba(255, 255, 255, 0.35)` top to `rgba(255, 255, 255, 0.50)` bottom (`#AE8A97` → `#BD99A7`).
   - **Card Header (`Email Preview`)**: M3 `Headline Small` (`24px`, Bold) in `#FFFFFF`.
   - **Rendered Digest Frame (Recommended for Implementation)**: Embed an inner `#FFFFFF` (`surfaceContainerLowest`) rounded sheet below the `Email Preview` title so rendered MimeKit HTML digest blocks display with true email client contrast.

---

## 4. Accessibility & Contrast Audit

Measured WCAG 2.1 contrast ratios from the exact colors sampled in [UpdateServices.png](./UI_Mocks/UpdateServices.png):

| Foreground | Background | Ratio | WCAG 2.1 Status & Recommendation |
| :--- | :--- | :--- | :--- |
| `#31111D` (Title) | `#7D5260` (Canvas) | **2.64 : 1** | **Fails AA** (`3.0:1` large / `4.5:1` normal). Keep `#31111D` only on light surfaces (`#CAC4D0` / `#FFD8E4`), or shift the title on `#7D5260` to `#FFFFFF` (`6.47:1`) or `#FFD8E4` (`4.99:1`). |
| `#EFB8C8` (`Hello, $username`) | `#7D5260` (Canvas) | **3.81 : 1** | **Passes AA Large Text** (`>= 3.0:1` at `18pt+` or `14pt+` bold). Keep bold/large; use `#FFD8E4` (`4.99:1`) or `#FFFFFF` (`6.47:1`) for small text. |
| `#FFFFFF` (Text) | `#7D5260` (Canvas) | **6.47 : 1** | **Passes AA Normal Text** (`>= 4.5:1`). |
| `#633B48` (`Select Services`) | `#CAC4D0` (Left Card) | **5.48 : 1** | **Passes AA Normal Text** (`>= 4.5:1`). |
| `#31111D` (Chip / Body Text) | `#CAC4D0` (Left Card) | **10.03 : 1** | **Passes AAA**. Ideal for service chip text and card body text. |
| `#FFFFFF` (`Email Preview`) | `#926E7C` (Right Card) | **4.43 : 1** | **Passes AA Large Text** (`>= 3.0:1`, just under `4.5:1` for small body text). Safe for the large bold heading; use an inner `#FFFFFF` card or `#633B48` backdrop for small preview body copy. |
| `#FFFFFF` (`AUTO COMPLETE...`) | `#D9D9D9` (Placeholder) | **1.41 : 1** | **Fails AA** — wireframe placeholder only. Replace `#D9D9D9` with `#E6E0E9` (`surfaceContainerHighest`) + `#201A1C` (`onSurface`) text (`13.22:1`) or `#514347` (`onSurfaceVariant`) placeholder text (`7.22:1`). |

---

## 5. CSS Custom Properties (Implementation Reference)

```css
:root {
  /* StockEmailSystem — Mock Brand Canvas & Glass Tokens */
  --ses-canvas-bg: #7d5260;
  --ses-canvas-divider: #633b48;
  --ses-greeting-accent: #efb8c8;
  --ses-glass-surface: rgba(255, 255, 255, 0.16);
  --ses-glass-border-top: rgba(255, 255, 255, 0.35);
  --ses-glass-border-bottom: rgba(255, 255, 255, 0.50);

  /* M3 Semantic Color Roles — Light Scheme (Brand-Mapped from #7D5260) */
  --md-sys-color-primary: #7d5260;
  --md-sys-color-on-primary: #ffffff;
  --md-sys-color-primary-container: #ffd8e4;
  --md-sys-color-on-primary-container: #31111d;

  --md-sys-color-secondary: #625b71;
  --md-sys-color-on-secondary: #ffffff;
  --md-sys-color-secondary-container: #e8def8;
  --md-sys-color-on-secondary-container: #1d192b;

  --md-sys-color-tertiary: #7a590c;
  --md-sys-color-on-tertiary: #ffffff;
  --md-sys-color-tertiary-container: #ffdea6;
  --md-sys-color-on-tertiary-container: #271900;

  --md-sys-color-surface: #fff8f8;
  --md-sys-color-surface-container-lowest: #ffffff;
  --md-sys-color-surface-container-low: #f9f1f3;
  --md-sys-color-surface-container: #f3ebed;
  --md-sys-color-surface-container-high: #ede5e7;
  --md-sys-color-surface-container-highest: #e6e0e9;

  --md-sys-color-on-surface: #201a1c;
  --md-sys-color-on-surface-variant: #514347;
  --md-sys-color-outline: #837377;
  --md-sys-color-outline-variant: #cac4d0;

  --md-sys-color-error: #ba1a1a;
  --md-sys-color-on-error: #ffffff;
  --md-sys-color-error-container: #ffdad6;
  --md-sys-color-on-error-container: #410002;

  /* Shape */
  --md-sys-shape-corner-small: 8px;
  --md-sys-shape-corner-medium: 12px;
}

[data-theme="dark"] {
  /* M3 Semantic Color Roles — Dark Scheme (Mauve/Rose) */
  --md-sys-color-primary: #efb8c8;
  --md-sys-color-on-primary: #492532;
  --md-sys-color-primary-container: #633b48;
  --md-sys-color-on-primary-container: #ffd8e4;

  --md-sys-color-secondary: #ccc2dc;
  --md-sys-color-on-secondary: #332d41;
  --md-sys-color-secondary-container: #4a4458;
  --md-sys-color-on-secondary-container: #e8def8;

  --md-sys-color-tertiary: #efbd94;
  --md-sys-color-on-tertiary: #48290c;

  --md-sys-color-surface: #181214;
  --md-sys-color-surface-container-lowest: #120d0f;
  --md-sys-color-surface-container-low: #201a1c;
  --md-sys-color-surface-container: #251e20;
  --md-sys-color-surface-container-high: #2f282a;
  --md-sys-color-surface-container-highest: #3b3335;

  --md-sys-color-on-surface: #ece0e2;
  --md-sys-color-on-surface-variant: #cac4d0;
  --md-sys-color-outline: #9d8d92;
  --md-sys-color-outline-variant: #514347;
}
```
