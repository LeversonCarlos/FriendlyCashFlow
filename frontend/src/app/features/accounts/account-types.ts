import { AccountType } from '../../core/api/models';
import { IconName } from '../../shared/icon';

/** In the order they are listed on screen. */
export const ACCOUNT_TYPES: AccountType[] = [
  'bank',
  'general',
  'creditCard',
  'investment',
  'service',
];
export const ACCOUNT_ICON: Record<AccountType, IconName> = {
  general: 'wallet',
  bank: 'bank',
  creditCard: 'card',
  investment: 'investment',
  service: 'receipt',
};
