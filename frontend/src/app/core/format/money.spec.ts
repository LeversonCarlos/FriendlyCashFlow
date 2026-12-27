import { parseAmount, roundCents } from './money';

describe('parseAmount', () => {
  it.each([
    ['12', 12],
    ['1234,5', 1234.5],
    ['1.234,56', 1234.56],
    ['1,234.56', 1234.56],
    ['R$ 1.234,56', 1234.56],
    ['0,07', 0.07],
    ['-12,30', -12.3],
  ])('reads "%s" the way it was typed', (text, amount) => {
    expect(parseAmount(text)).toBe(amount);
  });

  it('takes a separator before three digits as thousands, not cents', () => {
    expect(parseAmount('1.234')).toBe(1234);
    expect(parseAmount('1,234')).toBe(1234);
    expect(parseAmount('1.234.567')).toBe(1234567);
  });

  it('keeps amounts in whole cents', () => {
    expect(parseAmount('19,9')).toBe(19.9);
    expect(roundCents(0.1 + 0.2)).toBe(0.3);
    expect(roundCents(72634.349999)).toBe(72634.35);
  });

  it.each(['', '   ', 'abc', null, undefined, ',', '-'])('answers null for "%s"', (text) => {
    expect(parseAmount(text)).toBeNull();
  });
});
