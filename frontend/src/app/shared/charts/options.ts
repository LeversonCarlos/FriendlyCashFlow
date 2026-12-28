import { EChartsCoreOption } from 'echarts/core';
import { ChartColors } from './chart-theme';

export interface Series {
  name: string;
  values: number[];
  /** Index in the categorical palette. A series keeps its colour wherever it appears. */
  color: number;
  /** Bars stacked on the same key share a column. */
  stack?: string;
  /**
   * A line the others are read against (a price index, a target): dashed, in the grey of the
   * axis and without markers, so that it never passes for one more thing being measured.
   */
  reference?: boolean;
}

export interface CartesianChart {
  categories: string[];
  bars?: Series[];
  lines?: Series[];
  money: (value: number) => string;
  compact: (value: number) => string;
}

const FONT = "'IBM Plex Sans', system-ui, sans-serif";

/**
 * Columns and lines over time, on a single value axis. The marks follow the house rules:
 * slim columns with rounded ends and a gap between neighbours, 2px lines, a quiet grid,
 * a legend whenever there is more than one series and a tooltip listing every series of the period.
 */
export function cartesian(chart: CartesianChart, colors: ChartColors): EChartsCoreOption {
  const bars = chart.bars ?? [];
  const lines = chart.lines ?? [];
  const stacked = bars.some((series) => series.stack);
  const lastOfStack = new Map(
    bars.map((series, index) => [series.stack ?? `solo-${index}`, index]),
  );

  return {
    aria: { enabled: true },
    animationDuration: 300,
    textStyle: { fontFamily: FONT, color: colors.ink },
    color: [...bars, ...lines].map((series) =>
      series.reference ? colors.inkSoft : colors.series[series.color],
    ),
    grid: {
      left: 8,
      right: 12,
      top: bars.length + lines.length > 1 ? 40 : 16,
      bottom: 4,
      containLabel: true,
    },
    legend:
      bars.length + lines.length > 1
        ? {
            // Where the names do not fit in one line (a phone), the legend pages sideways
            // and never wraps over the plot.
            type: 'scroll',
            top: 0,
            left: 0,
            right: 0,
            pageIconSize: 10,
            pageIconColor: colors.inkSoft,
            pageIconInactiveColor: colors.line,
            pageTextStyle: { color: colors.inkSoft, fontFamily: FONT, fontSize: 12 },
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
      axisLabel: { color: colors.inkSoft, fontFamily: FONT, fontSize: 12, hideOverlap: true },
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
        showSymbol: !series.reference && series.values.length <= 13,
        lineStyle: series.reference ? { width: 1.5, type: 'dashed' } : { width: 2 },
        itemStyle: { borderColor: colors.surface, borderWidth: 2 },
        emphasis: { focus: 'series' },
      })),
    ],
  };
}
