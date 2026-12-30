import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ShowcaseShift, ShowcaseSignup } from '../../Models/ui.models';
import { ToastService } from '../../Core/Services/toast.service';
import { SessionService } from '../../Services/session.service';
import { HighlightDirective } from '../../Shared/Directive/highlight.directive';
import { StatusLabelPipe } from '../../Shared/Pipes/status-label.pipe';
import { NonBlankDirective } from '../../Shared/Valid/non-blank.validator';
import { PanelShellComponent } from '../../Shared/Components/panel-shell/panel-shell.component';
import { ShiftListComponent } from '../../Shared/Components/shift-list/shift-list.component';
import { ShiftRowComponent } from '../../Shared/Components/shift-row/shift-row.component';
import { SignupTableComponent } from '../../Shared/Components/signup-table/signup-table.component';
import { DataTableComponent, TableRow } from '../../Shared/Components/data-table/data-table.component';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { ConfirmDialogComponent } from '../../Shared/Components/confirm-dialog/confirm-dialog.component';

const EXAMPLE_SHIFTS: ShowcaseShift[] = [
  { id: 1, title: 'Welcome desk', start: '2027-03-14', status: 'Published', durationHours: 3.5 },
  { id: 2, title: 'Setup crew', start: '2027-03-21', status: 'Draft', durationHours: 2 },
  { id: 3, title: 'Community kitchen', start: '2027-04-04', status: 'Approved', durationHours: 4.25 },
];

const EXAMPLE_SIGNUPS: ShowcaseSignup[] = [
  { id: 1, volunteer: 'Example A', shift: 'Welcome desk', status: 'Approved' },
  { id: 2, volunteer: 'Example B', shift: 'Setup crew', status: 'Pending' },
];

/** Workspace foundation page: Stage 2 UI demos only, no API/session/KPI features. */
@Component({
  selector: 'app-overview',
  imports: [
    DatePipe,
    DecimalPipe,
    FormsModule,
    HighlightDirective,
    NonBlankDirective,
    StatusLabelPipe,
    PanelShellComponent,
    ShiftListComponent,
    ShiftRowComponent,
    SignupTableComponent,
    DataTableComponent,
    BadgeComponent,
    EmptyStateComponent,
    ConfirmDialogComponent,
  ],
  templateUrl: './overview.html',
  styleUrl: './overview.css',
})
export class OverviewComponent {
  readonly toastService = inject(ToastService);
  readonly session = inject(SessionService);
  private readonly destroyRef = inject(DestroyRef);

  readonly shifts = signal(EXAMPLE_SHIFTS);
  readonly signups = signal(EXAMPLE_SIGNUPS);
  readonly selectedShiftId = signal<number | null>(null);
  readonly confirmOpen = signal(false);
  readonly note = signal('');
  readonly exampleLabel = 'Local UI fixture — not VolunteerHub data';

  /** F16: local Profile Preview Form model — not a real/saved VolunteerHub profile. */
  profileDisplayName = 'Alex Example';
  profileBio = 'Community volunteer (local UI fixture)';
  readonly refReadout = signal('');
  readonly formError = signal('');

  readonly selectedShift = computed(() =>
    this.shifts().find((shift) => shift.id === this.selectedShiftId()) ?? null,
  );
  readonly totalExampleHours = computed(() =>
    this.shifts().reduce((total, shift) => total + shift.durationHours, 0),
  );

  readonly tableColumns = ['Example volunteer', 'Example shift', 'Example status'];
  readonly tableRows: TableRow[] = this.signups().map((signup) => ({
    'Example volunteer': signup.volunteer,
    'Example shift': signup.shift,
    'Example status': signup.status,
  }));

  constructor() {
    // F22: cleanup demonstration for a periodic timer via DestroyRef.
    let ticks = 0;
    const timer = setInterval(() => {
      ticks += 1;
      this.note.set(`Local preview timer ticks: ${ticks}`);
    }, 60000);
    this.destroyRef.onDestroy(() => clearInterval(timer));
  }

  onSelectShift(id: number): void {
    this.selectedShiftId.set(id);
    const shift = this.selectedShift();
    if (shift) {
      this.toastService.info(`Inspecting local example: ${shift.title}`, 'Example selection');
    }
  }

  onRequestConfirm(): void {
    this.confirmOpen.set(true);
  }

  onConfirmed(): void {
    this.confirmOpen.set(false);
    this.toastService.success('Local example action confirmed.', 'UI kit check');
  }

  onCancelled(): void {
    this.confirmOpen.set(false);
    this.toastService.warning('Local example action cancelled.', 'UI kit check');
  }

  /** F16: template-reference action reads the referenced control's value and calls focus(). */
  onInspectInput(control: HTMLInputElement | HTMLTextAreaElement, label: string): void {
    const value = control.value.trim();
    this.refReadout.set(`${label} value: “${value || '(empty)'}”`);
    this.formError.set(value ? '' : `${label} is empty — typing a value updates the preview.`);
    control.focus();
  }

  onResetProfilePreview(): void {
    this.profileDisplayName = 'Alex Example';
    this.profileBio = 'Community volunteer (local UI fixture)';
    this.refReadout.set('');
    this.formError.set('');
  }
}
