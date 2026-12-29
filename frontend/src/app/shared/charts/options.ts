import { EChartsCoreOption } from 'echarts/core';
import { ChartColors } from './chart-theme';

export interface Series {
  name: string;
  values: number[];
  /** Index in the categorical palette. A series keeps its colour wherever it appears. */
  color: number;
  /** Bars stacked on the same key share a column. */
  stack?: string;
}

export interface CartesianChart {
  categories: string[];
  bars?: Series[];
  lines?: Series[];
  money: (value: number) => string;
  compact: (value: number) => string;
}

export interface BalanceChart {
  /** One label per day, already written as it should be read. */
  days: string[];
  balances: number[];
  name: string;
  /** What the lowest day is called in the tooltip. */
  lowestName: string;
  money: (value: number) => string;
  compact: (value: number) => string;
}

const FONT = "'IBM Plex Sans', system-ui, sans-serif";

/**
 * A balance day by day. A balance holds from one movement to the next, so the line steps
 * and never slopes; the lowest day is the one thing marked, and the zero line shows up only
 * when the balance crosses it.
 */
export function balanceAhead(chart: BalanceChart, colors: ChartColors): EChartsCoreOption {
  const lowest = chart.balances.indexOf(Math.min(...chart.balances));
  const crossesZero = chart.balances.some((value) => value < 0);
  const critical = chart.balances[lowest] < 0;

  return {
    aria: { enabled: true },
    animationDuration: 300,
    textStyle: { fontFamily: FONT, color: colors.ink },
    color: [colors.series[0]],
    grid: { left: 8, right: 16, top: 16, bottom: 4, containLabel: true },
    tooltip: {
      trigger: 'axis',
      axisPointer: { type: 'line', lineStyle: { color: colors.inkSoft } },
      backgroundColor: colors.surface,
      borderColor: colors.line,
      padding: [8, 12],
      textStyle: { color: colors.ink, fontFamily: FONT, fontSize: 13 },
      valueFormatter: (value: unknown) => (value == null ? '' : chart.money(Number(value))),
    },
    xAxis: {
      type: 'category',
      data: chart.days,
      boundaryGap: false,
      axisTick: { show: false },
      axisLine: { lineStyle: { color: colors.line } },
      axisLabel: { color: colors.inkSoft, fontFamily: FONT, fontSize: 12, hideOverlap: true },
    },
    yAxis: {
      // From zero on purpose: what matters in a balance ahead is how close it gets to nothing.
      type: 'value',
      splitNumber: 3,
      axisLabel: {
        color: colors.inkSoft,
        fontFamily: FONT,
        fontSize: 12,
        formatter: (value: number) => chart.compact(value),
      },
      splitLine: { lineStyle: { color: colors.line, type: 'dashed' } },
    },
    series: [
      {
        type: 'line',
        name: chart.name,
        data: chart.balances,
        step: 'end',
        showSymbol: false,
        lineStyle: { width: 2 },
        emphasis: { focus: 'none' },
        markLine: crossesZero
          ? {
              silent: true,
              symbol: 'none',
              label: { show: false },
              lineStyle: { color: colors.critical, type: 'solid', width: 1 },
              data: [{ yAxis: 0 }],
            }
          : undefined,
      },
      {
        type: 'line',
        name: chart.lowestName,
        data: chart.balances.map((value, index) => (index === lowest ? value : null)),
        symbol: 'circle',
        symbolSize: 11,
        showSymbol: true,
        itemStyle: {
          color: critical ? colors.critical : colors.series[0],
          borderColor: colors.surface,
          borderWidth: 2,
        },
        tooltip: { show: false },
      },
    ],
  };
}

/**
 * Columns and lines over time, on a single value axis. The marks follow the house rules:
 * slim columns with rounded ends and a gap between neighbours, 2px lines, a quiet grid,
 * a legend whenever there is more than one series and a tooltip listing every series of the period.
 */
export function cartesian(chart: CartesianChart, colors: ChartColors): EChartsCoreOption {
  return cartesianOf(chart, colors);
}

/** How many lines the names of the series take across the window: a mark, the name and the gap after it. */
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
    color: [...bars, ...lines].map((series) => colors.series[series.color]),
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
            // Every name stays on screen: where they do not fit in one line (a phone) the
            // legend takes another, and the plot starts under it.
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
        // The surface shows through between segments and between neighbours.
        itemStyle: {
          borderRadius:
            lastOfStack.get(series.stack ?? `solo-${index}`) === index ? [4, 4, 0, 0] : 0,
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
