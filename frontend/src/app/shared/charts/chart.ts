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

    // Read before the guard: in `this.chart?.setOption(this.options())` the first run would not track the signal.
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
