import { EChartsCoreOption } from 'echarts/core';
import { ChartColors } from './chart-theme';

export interface Series {
  name: string;
  values: number[];
  color: number | 'flowIn' | 'flowOut' | 'ink';
  stack?: string;
}

export interface CartesianChart {
  categories: string[];
  bars?: Series[];
  lines?: Series[];
  money: (value: number) => string;
  compact: (value: number) => string;
}

const FONT = "'Archivo Variable', system-ui, sans-serif";

export function cartesian(chart: CartesianChart, colors: ChartColors): EChartsCoreOption {
  return cartesianOf(chart, colors);
}

function linesOfLegend(names: readonly string[]): number {
  const room = Math.max(240, Math.min(globalThis.innerWidth ?? 1200, 1200) - 40);
  let lines = 1;
  let used = 0;
  for (const name of names) {
    const width = 10 + 6 + name.length * 7.4 + 18;
    if (used > 0 && used + width > room) {
      lines++;
      used = 0;
    }
    used += width;
  }
  return lines;
}

function cartesianOf(chart: CartesianChart, colors: ChartColors): EChartsCoreOption {
  const bars = chart.bars ?? [];
  const lines = chart.lines ?? [];
  const drawn = bars.length + lines.length;
  const legendLines = linesOfLegend([...bars, ...lines].map((series) => series.name));
  const stacked = bars.some((series) => series.stack);
  const lastOfStack = new Map(
    bars.map((series, index) => [series.stack ?? `solo-${index}`, index]),
  );

  return {
    aria: { enabled: true },
    animationDuration: 300,
    textStyle: { fontFamily: FONT, color: colors.ink },
    color: [...bars, ...lines].map(({ color }) =>
      typeof color === 'number' ? colors.series[color] : colors[color],
    ),
    grid: {
      left: 8,
      right: 12,
      top: drawn > 1 ? 18 + legendLines * 22 : 16,
      bottom: 4,
      containLabel: true,
    },
    legend:
      drawn > 1
        ? {
            type: 'plain',
            top: 0,
            left: 0,
            right: 0,
            icon: 'roundRect',
            itemWidth: 10,
            itemHeight: 10,
            itemGap: 18,
            textStyle: { color: colors.inkSoft, fontFamily: FONT, fontSize: 13 },
          }
        : undefined,
    tooltip: {
      trigger: 'axis',
      axisPointer: {
        type: bars.length ? 'shadow' : 'line',
        shadowStyle: { color: colors.line, opacity: 0.35 },
        lineStyle: { color: colors.inkSoft },
      },
      backgroundColor: colors.surface,
      borderColor: colors.line,
      padding: [8, 12],
      textStyle: { color: colors.ink, fontFamily: FONT, fontSize: 13 },
      valueFormatter: (value: unknown) => chart.money(Number(value)),
    },
    xAxis: {
      type: 'category',
      data: chart.categories,
      axisTick: { show: false },
      axisLine: { lineStyle: { color: colors.line } },
      axisLabel: {
        color: colors.inkSoft,
        fontFamily: FONT,
        fontSize: 12,
        hideOverlap: true,
      },
    },
    yAxis: {
      type: 'value',
      splitNumber: 4,
      axisLabel: {
        color: colors.inkSoft,
        fontFamily: FONT,
        fontSize: 12,
        formatter: (value: number) => chart.compact(value),
      },
      splitLine: { lineStyle: { color: colors.line, type: 'dashed' } },
    },
    series: [
      ...bars.map((series, index) => ({
        type: 'bar',
        name: series.name,
        data: series.values,
        stack: series.stack,
        barMaxWidth: stacked ? 26 : 14,
        barGap: '25%',
        itemStyle: {
          borderRadius:
            lastOfStack.get(series.stack ?? `solo-${index}`) === index ? [2, 2, 0, 0] : 0,
          borderColor: colors.surface,
          borderWidth: stacked ? 1 : 0,
        },
        emphasis: { focus: 'series' },
      })),
      ...lines.map((series) => ({
        type: 'line',
        name: series.name,
        data: series.values,
        symbol: 'circle',
        symbolSize: 8,
        showSymbol: series.values.length <= 13,
        lineStyle: { width: 2 },
        itemStyle: { borderColor: colors.surface, borderWidth: 2 },
        emphasis: { focus: 'series' },
      })),
    ],
  };
}
