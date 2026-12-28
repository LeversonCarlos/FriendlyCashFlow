import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  ArrowDownRight,
  ArrowLeftRight,
  ArrowRight,
  ArrowUpRight,
  Banknote,
  BookOpen,
  Building2,
  CalendarClock,
  CalendarDays,
  ChartColumn,
  Check,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  ChevronsUpDown,
  Circle,
  CircleAlert,
  CircleCheck,
  CodeXml,
  Copy,
  CreditCard,
  Download,
  Ellipsis,
  EllipsisVertical,
  ExternalLink,
  Eye,
  EyeOff,
  FileSpreadsheet,
  Filter,
  FolderTree,
  History,
  House,
  IconNode,
  Info,
  KeyRound,
  Landmark,
  Languages,
  ListChecks,
  LogOut,
  Menu,
  PanelLeftClose,
  PanelLeftOpen,
  Monitor,
  Moon,
  Pencil,
  PiggyBank,
  Plus,
  Receipt,
  RefreshCw,
  Repeat,
  Search,
  Settings,
  ShieldCheck,
  Sparkles,
  Sun,
  Tags,
  Target,
  Trash2,
  TrendingDown,
  TrendingUp,
  TriangleAlert,
  Undo2,
  Upload,
  User,
  Users,
  Wallet,
  WifiOff,
  X,
} from 'lucide';

/** The icons the application draws. Listing them here keeps the rest of the library out of the bundle. */
const ICONS = {
  'arrow-down-right': ArrowDownRight,
  'arrow-right': ArrowRight,
  'arrow-up-right': ArrowUpRight,
  alert: TriangleAlert,
  audit: History,
  bank: Landmark,
  book: BookOpen,
  budget: Target,
  calendar: CalendarDays,
  card: CreditCard,
  cash: Banknote,
  categories: Tags,
  chart: ChartColumn,
  check: Check,
  'chevron-down': ChevronDown,
  'chevron-left': ChevronLeft,
  'chevron-right': ChevronRight,
  close: X,
  code: CodeXml,
  company: Building2,
  copy: Copy,
  critical: CircleAlert,
  delete: Trash2,
  download: Download,
  edit: Pencil,
  entries: ListChecks,
  external: ExternalLink,
  filter: Filter,
  hide: EyeOff,
  home: House,
  info: Info,
  investment: PiggyBank,
  key: KeyRound,
  language: Languages,
  menu: Menu,
  'menu-collapse': PanelLeftClose,
  'menu-expand': PanelLeftOpen,
  more: Ellipsis,
  'more-vertical': EllipsisVertical,
  offline: WifiOff,
  paid: CircleCheck,
  pending: Circle,
  plus: Plus,
  receipt: Receipt,
  recurrence: Repeat,
  refresh: RefreshCw,
  scheduled: CalendarClock,
  search: Search,
  settings: Settings,
  shield: ShieldCheck,
  show: Eye,
  'sign-out': LogOut,
  sparkles: Sparkles,
  spreadsheet: FileSpreadsheet,
  switch: ChevronsUpDown,
  'theme-dark': Moon,
  'theme-light': Sun,
  'theme-system': Monitor,
  transfer: ArrowLeftRight,
  tree: FolderTree,
  'trend-down': TrendingDown,
  'trend-up': TrendingUp,
  undo: Undo2,
  upload: Upload,
  user: User,
  users: Users,
  wallet: Wallet,
} satisfies Record<string, IconNode>;

export type IconName = keyof typeof ICONS;

@Component({
  selector: 'fcf-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[style.--icon-size.px]': 'size()', 'aria-hidden': 'true' },
  styles: `
    :host {
      display: inline-flex;
      flex: none;
      width: var(--icon-size, 20px);
      height: var(--icon-size, 20px);
      /* In a line of text the icon is centred on the height of the capitals, whatever the size
         of either: no screen has to nudge it. In a row laid out by flex this does not apply. */
      vertical-align: calc((1cap - var(--icon-size, 20px)) / 2);
    }
    svg {
      width: 100%;
      height: 100%;
      fill: none;
      stroke: currentColor;
      stroke-width: 1.75;
      stroke-linecap: round;
      stroke-linejoin: round;
    }
  `,
  template: `
    <svg viewBox="0 0 24 24" focusable="false">
      @for (shape of shapes(); track $index) {
        @switch (shape.tag) {
          @case ('path') {
            <path [attr.d]="shape.attrs['d']" />
          }
          @case ('circle') {
            <circle
              [attr.cx]="shape.attrs['cx']"
              [attr.cy]="shape.attrs['cy']"
              [attr.r]="shape.attrs['r']"
            />
          }
          @case ('rect') {
            <rect
              [attr.x]="shape.attrs['x']"
              [attr.y]="shape.attrs['y']"
              [attr.width]="shape.attrs['width']"
              [attr.height]="shape.attrs['height']"
              [attr.rx]="shape.attrs['rx']"
              [attr.ry]="shape.attrs['ry']"
            />
          }
          @case ('line') {
            <line
              [attr.x1]="shape.attrs['x1']"
              [attr.y1]="shape.attrs['y1']"
              [attr.x2]="shape.attrs['x2']"
              [attr.y2]="shape.attrs['y2']"
            />
          }
          @case ('polyline') {
            <polyline [attr.points]="shape.attrs['points']" />
          }
          @case ('ellipse') {
            <ellipse
              [attr.cx]="shape.attrs['cx']"
              [attr.cy]="shape.attrs['cy']"
              [attr.rx]="shape.attrs['rx']"
              [attr.ry]="shape.attrs['ry']"
            />
          }
        }
      }
    </svg>
  `,
})
export class Icon {
  readonly name = input.required<IconName>();
  readonly size = input<number>();

  protected readonly shapes = computed(() =>
    (ICONS[this.name()] as IconNode).map(([tag, attrs]) => ({ tag, attrs })),
  );
}
