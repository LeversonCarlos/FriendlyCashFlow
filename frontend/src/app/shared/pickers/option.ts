import { IconName } from '../icon';

export interface PickerOption {
  id: number;
  text: string;
  icon?: IconName;
  group?: string;
  hint?: string;
}

export interface PickerGroup {
  label: string;
  options: PickerOption[];
}

export const fold = (text: string) =>
  text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .toLowerCase();

export function matching(options: PickerOption[], typed: string): PickerGroup[] {
  const words = fold(typed).split(/\s+/).filter(Boolean);
  const groups: PickerGroup[] = [];
  for (const option of options) {
    const text = fold(option.text);
    if (!words.every((word) => text.includes(word))) continue;
    const label = option.group ?? '';
    const group = groups.find((candidate) => candidate.label === label);
    if (group) group.options.push(option);
    else groups.push({ label, options: [option] });
  }
  return groups;
}
