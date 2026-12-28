import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  effect,
  inject,
  input,
  output,
} from '@angular/core';
import { BarChart, LineChart, ScatterChart } from 'echarts/charts';
import {
  AriaComponent,
  GridComponent,
  LegendComponent,
  MarkLineComponent,
  TooltipComponent,
} from 'echarts/components';
import { ECharts, EChartsCoreOption, init, use } from 'echarts/core';
import { SVGRenderer } from 'echarts/renderers';

use([
  BarChart,
  LineChart,
  ScatterChart,
  GridComponent,
  TooltipComponent,
  LegendComponent,
  MarkLineComponent,
  AriaComponent,
  SVGRenderer,
]);

export interface ChartPoint {
  seriesName: string;
  name: string;
  dataIndex: number;
}

/** Draws a chart described by an ECharts option and keeps it fitted to its box. */
@Component({
  selector: 'fcf-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'chart', role: 'img', '[attr.aria-label]': 'label()' },
  template: '',
  styles: ':host { display: block; }',
})
export class Chart {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private chart: ECharts | null = null;

  readonly options = input.required<EChartsCoreOption>();
  /** What the chart shows, for who cannot see it. */
  readonly label = input.required<string>();
  readonly pointClick = output<ChartPoint>();

  constructor() {
    afterNextRender(() => {
      this.chart = init(this.host, null, { renderer: 'svg' });
      this.chart.setOption(this.options(), { notMerge: true });
      this.chart.on('click', (event) =>
        this.pointClick.emit({
          seriesName: event.seriesName ?? '',
          name: event.name,
          dataIndex: event.dataIndex,
        }),
      );

      this.resizing = new ResizeObserver(() => this.chart?.resize());
      this.resizing.observe(this.host);
    });

    // The options are read before anything else: with `this.chart?.setOption(this.options())`
    // the first run, when there is no chart yet, never reached the signal, so the effect had
    // nothing to wait for and a chart was drawn once and never again.
    effect(() => {
      const options = this.options();
      this.chart?.setOption(options, { notMerge: true });
    });

    inject(DestroyRef).onDestroy(() => {
      this.resizing?.disconnect();
      this.chart?.dispose();
    });
  }

  private resizing: ResizeObserver | null = null;
}
