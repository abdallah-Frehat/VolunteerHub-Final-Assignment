import { DatePipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable, Subject, combineLatest, finalize, of, startWith, switchMap } from 'rxjs';
import { fromLocalInput, toLocalInput } from '../../Core/local-time';
import { LoadState, toLoadState } from '../../Core/load-state';
import { optionalIntParam, readRouteId } from '../../Core/query-params';
import { ToastService } from '../../Core/Services/toast.service';
import { CreateShiftRequestDto, EventResponseDto, UpdateShiftRequestDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';
import { dateOrderValidator, positiveCapacityValidator } from '../../Shared/Valid/validators';

/** F32 / F50: creates or edits a shift inside the dates of its event. */
@Component({
  selector: 'app-shift-form',
  imports: [DatePipe, ReactiveFormsModule, RouterLink, EmptyStateComponent, SkeletonListComponent],
  templateUrl: './shift-form.html',
  styleUrl: './shift-form.css',
})
export class ShiftFormComponent {
  private readonly fb = inject(FormBuilder);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);

  readonly submitted = signal(false);
  readonly busy = signal(false);
  readonly formError = signal('');
  readonly event = signal<EventResponseDto | null>(null);
  readonly eventId = signal<number | null>(null);
  readonly shiftId = signal<number | null>(null);
  readonly reload$ = new Subject<void>();
  readonly loading = signal<LoadState<unknown>>({ status: 'loading' });
  /** The shift being edited; null while creating or when the event has no such shift. */
  readonly shift = computed(
    () => this.event()?.shifts.find((shift) => shift.id === this.shiftId()) ?? null,
  );
  readonly available = computed(
    () => this.event() !== null && (this.shiftId() === null || this.shift() !== null),
  );

  readonly form = this.fb.nonNullable.group(
    {
      startTime: ['', Validators.required],
      endTime: ['', Validators.required],
      capacity: ['', [Validators.required, positiveCapacityValidator]],
      // Optional: the API uses the event title for a new shift without one.
      title: ['', [Validators.maxLength(150)]],
    },
    { validators: [dateOrderValidator('startTime', 'endTime')] },
  );

  constructor() {
    combineLatest([this.route.paramMap, this.reload$.pipe(startWith(undefined))])
      .pipe(
        switchMap(([params]) => {
          const id = readRouteId(params, 'eventId');
          const shiftId = optionalIntParam(params, 'shiftId');
          this.eventId.set(id);
          this.shiftId.set(shiftId);
          this.form.reset();
          this.event.set(null);
          const request: Observable<EventResponseDto | null> =
            id === null ? of(null) : this.api.getEvent(id);
          return request.pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        this.loading.set(state);
        if (state.status !== 'ready') return;
        this.event.set(state.data);
        const shift = this.shift();
        if (!shift) return;
        this.form.patchValue({
          startTime: toLocalInput(shift.startTime),
          endTime: toLocalInput(shift.endTime),
          capacity: String(shift.capacity),
          title: shift.title,
        });
      });
  }

  submit(): void {
    if (this.busy()) return;
    this.submitted.set(true);
    this.form.markAllAsTouched();
    this.formError.set('');
    if (this.form.invalid) {
      this.formError.set(
        this.form.hasError('invalidDate')
          ? 'Enter valid start and end times.'
          : 'Fix the highlighted fields: ordered times and a positive whole capacity.',
      );
      return;
    }
    if (this.eventId() === null) {
      this.formError.set('A valid numeric event id is required in the URL.');
      return;
    }

    const value = this.form.getRawValue();
    const event = this.event();
    const shift = this.shift();
    const startTime = fromLocalInput(value.startTime, shift?.startTime, event?.startDate);
    const endTime = fromLocalInput(value.endTime, shift?.endTime, event?.endDate);
    if (
      event &&
      (Date.parse(startTime) < Date.parse(event.startDate) ||
        Date.parse(endTime) > Date.parse(event.endDate))
    ) {
      this.formError.set('The shift must start and end within the event dates.');
      return;
    }
    const body: CreateShiftRequestDto & UpdateShiftRequestDto = {
      startTime,
      endTime,
      capacity: Number(value.capacity),
      title: value.title.trim() || null,
    };

    this.busy.set(true);
    const request = this.shiftId()
      ? this.api.updateShift(this.shiftId()!, body)
      : this.api.createShift(this.eventId()!, body);
    request
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (shift) => {
          this.toast.success(`“${shift.title}” was saved.`, 'Shift saved');
          void this.router.navigate(['/dashboard/coordinator/events', this.eventId()]);
        },
        error: (error: unknown) => this.formError.set(this.errors.report(error).message),
      });
  }
}
