import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  booleanAttribute,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { EntriesApi } from '../../core/api/ledger.api';
import { EntryType, PatternSuggestion } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { SignalControl } from './signal-control';

const SUGGESTION_DELAY = 180;

/**
 * The description of an entry. Typing suggests what was used before, with the category and the
 * usual value that went with it; whoever has the field decides what to do with those (`taken`).
 */
@Component({
  selector: 'fcf-description-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatAutocompleteModule, MatFormFieldModule, MatInputModule],
  host: { '[class.compact-field]': 'compact()' },
  styles: `
    :host {
      display: block;
    }
    input {
      text-overflow: ellipsis;
    }
    // What tells one suggestion from another is its description: when the line is short, the
    // category gives way first and the value never does.
    .suggestion {
      display: flex;
      align-items: baseline;
      gap: 12px;
      width: 100%;
    }
    .text,
    .category {
      min-width: 0;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .text {
      flex: 0 1 auto;
    }
    .category {
      flex: 1 9999 auto;
    }
    .num {
      flex: none;
    }
  `,
  template: `
    <mat-form-field>
      @if (!compact()) {
        <mat-label>{{ label() }}</mat-label>
      }
      <input
        #field
        matInput
        type="text"
        maxlength="500"
        autocomplete="off"
        [value]="value() ?? ''"
        [required]="required()"
        [disabled]="isDisabled()"
        [errorStateMatcher]="errors"
        [attr.aria-label]="compact() ? label() : null"
        [attr.cdkFocusInitial]="initial() ? '' : null"
        [matAutocomplete]="known"
        (input)="describe(field.value)"
        (blur)="markTouched()"
      />
      <mat-autocomplete
        #known="matAutocomplete"
        [panelWidth]="compact() ? 'auto' : ''"
        (optionSelected)="take($event.option.value)"
      >
        @for (suggestion of suggestions(); track suggestion.id) {
          <mat-option [value]="suggestion.text">
            <span class="suggestion">
              <span class="text">{{ suggestion.text }}</span>
              <span class="muted small category">{{ suggestion.categoryText }}</span>
              @if (suggestion.usualValue) {
                <span class="muted small num">{{ fmt.money(suggestion.usualValue) }}</span>
              }
            </span>
          </mat-option>
        }
      </mat-autocomplete>
      @if (error(); as message) {
        <mat-hint class="critical">{{ message }}</mat-hint>
      }
    </mat-form-field>
  `,
})
export class DescriptionField extends SignalControl<string> {
  private readonly entries = inject(EntriesApi);
  protected readonly fmt = inject(Formatter);

  readonly type = input.required<EntryType>();
  /** In a row of a table: no label above, the height of the controls beside it. */
  readonly compact = input(false, { transform: booleanAttribute });
  /** Where the form starts when it opens. */
  readonly initial = input(false, { transform: booleanAttribute });
  /** A description used before was picked from the list. */
  readonly taken = output<PatternSuggestion>();

  protected readonly suggestions = signal<PatternSuggestion[]>([]);
  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    super();
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  protected describe(text: string): void {
    this.commit(text);
    clearTimeout(this.timer);
    if (text.trim().length < 2) {
      this.suggestions.set([]);
      return;
    }
    this.timer = setTimeout(async () => {
      const found = await this.entries.suggestions(this.type(), text.trim()).catch(() => []);
      if (this.value() === text) this.suggestions.set(found);
    }, SUGGESTION_DELAY);
  }

  protected take(text: string): void {
    clearTimeout(this.timer);
    const suggestion = this.suggestions().find((candidate) => candidate.text === text);
    this.suggestions.set([]);
    if (!suggestion) return;
    this.commit(suggestion.text);
    this.taken.emit(suggestion);
  }
}
