import { Overlay, OverlayRef } from '@angular/cdk/overlay';
import { TemplatePortal } from '@angular/cdk/portal';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  TemplateRef,
  ViewContainerRef,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { MatBottomSheet, MatBottomSheetRef } from '@angular/material/bottom-sheet';
import { Viewport } from '../core/viewport';
import { BELOW } from './pickers/option-filter';

/**
 * What a control of a bar opens: a panel under the control on a wide window, and a sheet that
 * comes up from the bottom of the screen on a phone, where a thumb reaches it. The control
 * that opens it is given as `origin`; what goes inside is the content.
 */
@Component({
  selector: 'fcf-drop',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host {
      display: none;
    }
    .drop {
      overflow-y: auto;
    }
    // Material pads its sheet; what is inside runs from edge to edge, as it does in the panel.
    .sheet {
      margin: 0 -16px;
      padding-bottom: env(safe-area-inset-bottom);
    }
  `,
  template: `
    <ng-template #content>
      <div
        class="drop"
        role="dialog"
        [class.popover]="!sheeted()"
        [class.sheet]="sheeted()"
        [attr.aria-label]="label()"
      >
        <ng-content />
      </div>
    </ng-template>
  `,
})
export class Drop {
  private readonly overlay = inject(Overlay);
  private readonly sheets = inject(MatBottomSheet);
  private readonly container = inject(ViewContainerRef);
  private readonly viewport = inject(Viewport);

  readonly origin = input.required<HTMLElement>();
  readonly label = input('');

  private readonly content = viewChild.required<TemplateRef<unknown>>('content');
  private panel: OverlayRef | null = null;
  private sheet: MatBottomSheetRef | null = null;

  readonly opened = signal(false);
  protected readonly sheeted = signal(false);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.close());
  }

  toggle(): void {
    if (this.opened()) this.close();
    else this.open();
  }

  open(): void {
    if (this.opened()) return;
    this.sheeted.set(this.viewport.phone());
    if (this.sheeted()) this.openSheet();
    else this.openPanel();
    this.opened.set(true);
  }

  close(): void {
    this.panel?.dispose();
    this.panel = null;
    this.sheet?.dismiss();
    this.sheet = null;
    this.opened.set(false);
  }

  private openSheet(): void {
    const sheet = this.sheets.open(this.content(), {
      viewContainerRef: this.container,
      ariaLabel: this.label(),
    });
    this.sheet = sheet;
    sheet.afterDismissed().subscribe(() => {
      if (this.sheet !== sheet) return;
      this.sheet = null;
      this.opened.set(false);
    });
  }

  private openPanel(): void {
    const panel = this.overlay.create({
      hasBackdrop: true,
      backdropClass: 'cdk-overlay-transparent-backdrop',
      scrollStrategy: this.overlay.scrollStrategies.reposition(),
      positionStrategy: this.overlay
        .position()
        .flexibleConnectedTo(this.origin())
        .withPositions(BELOW)
        .withPush(true)
        .withViewportMargin(8),
    });
    panel.attach(new TemplatePortal(this.content(), this.container));
    panel.backdropClick().subscribe(() => this.close());
    panel.keydownEvents().subscribe((event) => event.key === 'Escape' && this.close());
    this.panel = panel;
  }
}
