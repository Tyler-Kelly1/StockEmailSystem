export interface DummyServiceBlockContent {
  headline: string;
  priceLine: string;
  sentimentLine: string;
  summary: string;
  keyTakeaways: string[];
}

const DUMMY_SERVICE_CONTENT: Readonly<Record<string, DummyServiceBlockContent>> =
  {
    NVDA_TICKER: {
      headline: 'NVIDIA Corporation (NVDA) — Momentum & AI Demand Pulse',
      priceLine: 'Last Close: $138.45 (+2.41%) · Volume: 44.8M · Range: $134.90 – $139.20',
      sentimentLine: 'Social Sentiment: Bullish (78% positive across 1,420 mentions)',
      summary:
        'Sample Preview: Institutional demand for next-generation data-center accelerators remained elevated into the closing bell, with options flow skewed toward upside calls ahead of cloud capex updates.',
      keyTakeaways: [
        'OHLCV session closed near upper quartile of intraday range on above-average liquidity.',
        'Community commentary highlights strong hyperscaler backlog visibility.',
      ],
    },
    MSFT_TICKER: {
      headline: 'Microsoft Corporation (MSFT) — Cloud & Enterprise Outlook',
      priceLine: 'Last Close: $424.10 (+0.86%) · Volume: 18.2M · Range: $420.15 – $425.40',
      sentimentLine: 'Social Sentiment: Constructive (69% positive across 890 mentions)',
      summary:
        'Sample Preview: Azure enterprise adoption and recurring productivity subscriptions continued to anchor steady upward price action with low realized volatility.',
      keyTakeaways: [
        'Steady institutional accumulation across morning and afternoon sessions.',
        'Enterprise Copilot seat expansion cited as primary catalyst in recent discussion.',
      ],
    },
    TEST_MOCK: {
      headline: 'Test Mock Digest Block (TEST_MOCK)',
      priceLine: 'Sample Signal: Synthetic V3 Pipeline Verification Payload',
      sentimentLine: 'Arbitrary Test Feed: Active & Verified',
      summary:
        'Sample Preview: "SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source." This mock block verifies end-to-end multi-source synthesis without external market API spend.',
      keyTakeaways: [
        'Confirms modular MimeKit HTML & Plain-Text block formatting.',
        'Safe synthetic fixture for testing 30-minute ET delivery slots.',
      ],
    },
  };

export function getDummyBlockContent(
  serviceId: string,
  displayName?: string,
): DummyServiceBlockContent {
  const known = DUMMY_SERVICE_CONTENT[serviceId];
  if (known) {
    return known;
  }

  const label = displayName ?? serviceId;
  return {
    headline: `${label} (${serviceId}) — Daily Intelligence Snapshot`,
    priceLine: 'Last Close: $104.25 (+1.18%) · Volume: 9.4M',
    sentimentLine: 'Market Sentiment: Neutral-Positive (64% positive)',
    summary: `Sample Preview: Automated executive summary synthesized for ${label} using your selected legal data sources. Real market data and AI synthesis run at your scheduled Eastern Time slot.`,
    keyTakeaways: [
      'Key technical support and session momentum summarized in plain language.',
      'Cross-source signal alignment checked prior to delivery.',
    ],
  };
}
