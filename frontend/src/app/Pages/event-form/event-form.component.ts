import { NgClass } from '@angular/common';
import { Component, DestroyRef, computed, inject, linkedSignal, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, combineLatest, finalize, forkJoin, map, of, startWith, switchMap, tap } from 'rxjs';
import { isEditableStatus } from '../../Core/event-access';
import { IMAGE_ACCEPT, imageFileError } from '../../Core/image-file';
import { fromLocalInput, toLocalInput } from '../../Core/local-time';
import { LoadState, toLoadState } from '../../Core/load-state';
import { readRouteId } from '../../Core/query-params';
import { ToastService } from '../../Core/Services/toast.service';
import {
  CreateEventRequestDto,
  EventResponseDto,
  SkillResponseDto,
  UpdateEventRequestDto,
} from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';
import {
  dateOrderValidator,
  nonBlank,
  requiredSkillsValidator,
} from '../../Shared/Valid/validators';

/** F32 / F48: event create (always a Draft) and edit, validated before the API decides. */
@Component({
  selector: 'app-event-form',
  imports: [NgClass, ReactiveFormsModule, RouterLink, EmptyStateComponent, SkeletonListComponent],
  templateUrl: './event-form.html',
  styleUrl: './event-form.css',
})
export class EventFormComponent {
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
  readonly skills = signal<SkillResponseDto[]>([]);
  readonly eventId = signal<number | null>(null);
  readonly loadedEvent = signal<EventResponseDto | null>(null);
  readonly reload$ = new Subject<void>();
  readonly loading = signal<LoadState<unknown>>({ status: 'loading' });
  /** The API refuses edits of completed and cancelled events. */
  readonly locked = computed(() => {
    const event = this.loadedEvent();
    return event !== null && !isEditableStatus(event.status);
  });

  readonly form = this.fb.nonNullable.group(
    {
      // F32: local bounds mirror CreateEventRequestDtoValidator so avoidable 400s are blocked first.
      title: ['', [Validators.required, nonBlank(), Validators.maxLength(150)]],
      description: ['', [Validators.required, nonBlank(), Validators.maxLength(2000)]],
      location: ['', [Validators.required, nonBlank(), Validators.maxLength(250)]],
      city: ['', [Validators.required, nonBlank(), Validators.maxLength(100)]],
      startDate: ['', Validators.required],
      endDate: ['', Validators.required],
      coverImageUrl: ['', [Validators.maxLength(500)]],
      // Any chat service; the API also accepts only full web addresses.
      groupLink: ['', [Validators.maxLength(500), Validators.pattern(/^\s*https?:\/\/[^\s/]+\S*\s*$/i)]],
      requiredSkillIds: this.fb.nonNullable.control<number[]>([], [requiredSkillsValidator]),
    },
    { validators: [dateOrderValidator('startDate', 'endDate')] },
  );

  readonly imageAccept = IMAGE_ACCEPT;
  /** A chosen file is uploaded with the form, so a cancelled edit leaves nothing on the server. */
  readonly coverFile = signal<File | null>(null);
  private readonly coverFileUrl = signal('');
  readonly coverError = signal('');
  private readonly coverUrl = toSignal(this.form.controls.coverImageUrl.valueChanges, {
    initialValue: '',
  });
  readonly coverPreview = computed(() => this.coverFileUrl() || this.coverUrl().trim());
  readonly coverMissing = linkedSignal({ source: this.coverPreview, computation: () => false });

  constructor() {
    combineLatest([this.route.paramMap, this.reload$.pipe(startWith(undefined))])
      .pipe(
        switchMap(([params]) => {
          const id = readRouteId(params, 'id');
          this.eventId.set(id);
          this.loadedEvent.set(null);
          this.form.reset();
          this.setCoverFile(null);
          return forkJoin({
            skills: this.api.getSkills(),
            event: id === null ? of(null) : this.api.getEvent(id),
          }).pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        this.loading.set(state);
        if (state.status !== 'ready') return;
        const { skills, event } = state.data;
        this.skills.set(skills);
        if (!event) return;
        this.loadedEvent.set(event);
        this.form.patchValue({
          title: event.title,
          description: event.description,
          location: event.location,
          city: event.city,
          startDate: toLocalInput(event.startDate),
          endDate: toLocalInput(event.endDate),
          coverImageUrl: event.coverImageUrl ?? '',
          groupLink: event.groupLink ?? '',
          requiredSkillIds: event.requiredSkills.map((skill) => skill.id),
        });
      });
    this.destroyRef.onDestroy(() => this.setCoverFile(null));
  }

  onCoverFile(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    // Choosing the same file again must fire another change event.
    input.value = '';
    if (!file) return;
    const error = imageFileError(file);
    this.coverError.set(error);
    if (error) return;
    this.form.controls.coverImageUrl.setValue('');
    this.setCoverFile(file);
  }

  /** An address replaces a chosen file: the event has one cover. */
  onCoverAddress(): void {
    this.coverError.set('');
    this.setCoverFile(null);
  }

  onRemoveCover(): void {
    this.onCoverAddress();
    this.form.controls.coverImageUrl.setValue('');
  }

  private setCoverFile(file: File | null): void {
    if (this.coverFileUrl()) URL.revokeObjectURL(this.coverFileUrl());
    this.coverFile.set(file);
    this.coverFileUrl.set(file ? URL.createObjectURL(file) : '');
  }

  toggleSkill(skillId: number): void {
    const current = this.form.controls.requiredSkillIds.value;
    const next = current.includes(skillId)
      ? current.filter((id) => id !== skillId)
      : [...current, skillId];
    this.form.controls.requiredSkillIds.setValue(next);
    this.form.controls.requiredSkillIds.markAsTouched();
  }

  submit(): void {
    if (this.busy()) return;
    this.submitted.set(true);
    this.form.markAllAsTouched();
    this.formError.set('');
    if (this.form.invalid) {
      this.formError.set(
        this.form.hasError('invalidDate')
          ? 'Enter valid start and end dates.'
          : 'Fix the highlighted fields. Nothing was saved yet.',
      );
      return;
    }

    const value = this.form.getRawValue();
    const body: CreateEventRequestDto & Partial<UpdateEventRequestDto> = {
      title: value.title.trim(),
      description: value.description.trim(),
      location: value.location.trim(),
      city: value.city.trim(),
      startDate: fromLocalInput(value.startDate, this.loadedEvent()?.startDate),
      endDate: fromLocalInput(value.endDate, this.loadedEvent()?.endDate),
      coverImageUrl: value.coverImageUrl.trim() || null,
      groupLink: value.groupLink.trim() || null,
      requiredSkillIds: value.requiredSkillIds,
    };

    this.busy.set(true);
    const file = this.coverFile();
    const cover$ = file
      ? this.api.uploadEventCover(file).pipe(
          map((result) => result.imageUrl),
          // Kept as the address, so saving again after a refusal does not upload twice.
          tap((url) => {
            this.setCoverFile(null);
            this.form.controls.coverImageUrl.setValue(url);
          }),
        )
      : of(body.coverImageUrl);
    cover$
      .pipe(
        switchMap((coverImageUrl) => {
          const id = this.eventId();
          const complete = { ...body, coverImageUrl };
          return id ? this.api.updateEvent(id, complete) : this.api.createEvent(complete);
        }),
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (event) => {
          this.toast.success(
            event.status === 'Draft'
              ? 'Saved as a draft. Add shifts, then publish it.'
              : 'Your changes were saved.',
            event.title,
          );
          void this.router.navigate(['/dashboard/coordinator/events', event.id]);
        },
        error: (error: unknown) => this.formError.set(this.errors.report(error).message),
      });
  }
}
