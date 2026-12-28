import { IconName } from '../icon';

/** Something that can be picked from a list: an account, a category. */
export interface PickerOption {
  id: number;
  text: string;
  icon?: IconName;
  /** Heading the option is listed under, e.g. the type of the account. */
  group?: string;
  /** A fact shown beside it, e.g. the balance of the account. */
  hint?: string;
}

export interface PickerGroup {
  label: string;
  options: PickerOption[];
}

/** Lower case and without accents, so that "agua" finds "Água". */
export const fold = (text: string) =>
  text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .toLowerCase();

/** The options that contain every word typed, in the order they came, under their headings. */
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
