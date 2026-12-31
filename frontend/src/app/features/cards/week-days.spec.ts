import { dayNames, daysText } from './week-days';

const names = dayNames('pt-BR', 'short');
const text = (...days: number[]) => daysText(days, names, (from, to) => `${from} a ${to}`);

describe('days of a rule', () => {
  it('says a run by its ends and the others by name, from Monday on', () => {
    expect(text(1, 2, 3, 4, 5)).toBe('seg a sex');
    expect(text(0, 6)).toBe('sáb, dom');
    expect(text(0, 5, 6)).toBe('sex a dom');
    expect(text(1, 3, 4, 5, 0)).toBe('seg, qua a sex, dom');
    expect(text(2)).toBe('ter');
  });

  it('names the days in the language of the reader', () => {
    expect(dayNames('en-US', 'long')[0]).toBe('Sunday');
    expect(dayNames('pt-BR', 'long').slice(5)).toEqual(['sexta', 'sábado']);
  });
});
