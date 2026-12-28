import { Component, provideZonelessChangeDetection, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { EChartsCoreOption } from 'echarts/core';
import { Chart } from './chart';

@Component({
  imports: [Chart],
  template: `<fcf-chart
    [options]="options()"
    label="Cash flow"
    style="width: 400px; height: 200px"
  />`,
})
class Host {
  readonly options = signal<EChartsCoreOption>(months(12));
}

function months(count: number): EChartsCoreOption {
  const names = Array.from({ length: count }, (_, index) => `m${index + 1}`);
  return {
    // Every label is asked for: with no real layout to measure, ECharts would skip some.
    xAxis: { type: 'category', data: names, axisLabel: { interval: 0 } },
    yAxis: { type: 'value' },
    series: [{ type: 'bar', data: names.map((_, index) => index + 1) }],
  };
}

describe('Chart', () => {
  const drawnLabels = (element: HTMLElement) =>
    [...element.querySelectorAll('svg text')]
      .map((text) => text.textContent ?? '')
      .filter((text) => /^m\d+$/.test(text));

  it('draws again when the period changes', async () => {
    TestBed.configureTestingModule({ providers: [provideZonelessChangeDetection()] });
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(drawnLabels(element)).toHaveLength(12);

    // Going from twelve months to six used to change the figures and leave the chart as it was.
    fixture.componentInstance.options.set(months(6));
    await fixture.whenStable();
    expect(drawnLabels(element)).toHaveLength(6);
  });
});
