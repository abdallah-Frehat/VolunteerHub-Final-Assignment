import { DatePipe, DecimalPipe, NgClass } from '@angular/common';
import {
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import {
  Observable,
  Subject,
  concat,
  finalize,
  forkJoin,
  map,
  of,
  startWith,
  switchMap,
  tap,
} from 'rxjs';
import { IMAGE_ACCEPT, imageFileError } from '../../Core/image-file';
import { LoadState, toLoadState } from '../../Core/load-state';
import { ToastService } from '../../Core/Services/toast.service';
import {
  SkillResponseDto,
  UpdateVolunteerProfileDto,
  VolunteerProfileResponseDto,
} from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

function pastDateValidator(control: AbstractControl<string>): ValidationErrors | null {
  const value = control.value?.trim();
  if (!value) return null;
  const time = Date.parse(value);
  if (!Number.isFinite(time)) return { invalidDate: true };
  // The API compares UTC days and does not accept today.
  return value < new Date().toISOString().slice(0, 10) ? null : { futureDate: true };
}

/** F32 / F61: the stored profile, and one form that edits its details, skills and photo. */
@Component({
  selector: 'app-profile',
  imports: [
    DatePipe,
    DecimalPipe,
    NgClass,
    ReactiveFormsModule,
    EmptyStateComponent,
    SkeletonListComponent,
  ],
  templateUrl: './profile.html',
  styleUrl: './profile.css',
})
export class ProfileComponent {
  private readonly fb = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  readonly session = inject(SessionService);

  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  readonly imageAccept = IMAGE_ACCEPT;
  readonly editing = signal(false);
  readonly submitted = signal(false);
  readonly busy = signal(false);
  readonly formError = signal('');
  readonly reload$ = new Subject<void>();
  readonly loading = signal<LoadState<unknown>>({ status: 'loading' });
  readonly profile = signal<VolunteerProfileResponseDto | null>(null);

  /** Only a Volunteer may save skills; the API answers 403 to the other roles. */
  readonly skills = signal<SkillResponseDto[]>([]);
  readonly selectedSkills = signal<readonly number[]>([]);

  readonly photo = signal<File | null>(null);
  readonly preview = signal('');
  readonly photoError = signal('');
  /** The stored file did not load, so the initial is shown instead. */
  readonly photoMissing = linkedSignal({
    source: () => this.profile()?.photoUrl,
    computation: () => false,
  });

  readonly form = this.fb.nonNullable.group({
    // F32: local bounds mirror UpdateVolunteerProfileDtoValidator so avoidable 400s are blocked first.
    city: ['', [Validators.maxLength(100)]],
    dateOfBirth: ['', [pastDateValidator]],
    bio: ['', [Validators.maxLength(500)]],
  });

  private readonly formValue = toSignal(this.form.valueChanges, { initialValue: this.form.value });
  /** Saving is offered only when something differs from what the API stored. */
  readonly profileChanged = computed(() => {
    const saved = this.profile();
    const value = this.formValue();
    return (
      !!saved &&
      ((value.city ?? '').trim() !== (saved.city ?? '') ||
        (value.dateOfBirth ?? '') !== (saved.dateOfBirth?.slice(0, 10) ?? '') ||
        (value.bio ?? '').trim() !== (saved.bio ?? ''))
    );
  });
  readonly skillsChanged = computed(() => {
    const saved = this.profile()?.skills ?? [];
    const selected = this.selectedSkills();
    return selected.length !== saved.length || saved.some((skill) => !selected.includes(skill.id));
  });

  readonly skillNames = computed(() =>
    (this.profile()?.skills ?? []).map((skill) => skill.name).join(', '),
  );
  readonly changed = computed(
    () => this.photo() !== null || this.profileChanged() || this.skillsChanged(),
  );

  constructor() {
    this.reload$
      .pipe(
        startWith(undefined),
        switchMap(() =>
          forkJoin({
            profile: this.api.getMyProfile(),
            skills: this.session.isVolunteer() ? this.api.getSkills() : of([]),
          }).pipe(toLoadState(this.errors)),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        this.loading.set(state);
        if (state.status !== 'ready') return;
        const { profile, skills } = state.data;
        this.profile.set(profile);
        this.skills.set(skills);
      });
    this.destroyRef.onDestroy(() => this.setPhoto(null));
  }

  onEdit(): void {
    const profile = this.profile();
    if (!profile) return;
    this.form.reset({
      city: profile.city ?? '',
      dateOfBirth: profile.dateOfBirth?.slice(0, 10) ?? '',
      bio: profile.bio ?? '',
    });
    this.selectedSkills.set(profile.skills.map((skill) => skill.id));
    this.setPhoto(null);
    this.photoError.set('');
    this.formError.set('');
    this.submitted.set(false);
    this.show(true);
  }

  onCancel(): void {
    this.setPhoto(null);
    this.show(false);
  }

  submit(): void {
    if (this.busy() || !this.changed()) return;
    this.submitted.set(true);
    this.form.markAllAsTouched();
    this.formError.set('');
    if (this.form.invalid) {
      this.formError.set(
        this.form.controls.dateOfBirth.hasError('futureDate')
          ? 'Date of birth must be in the past.'
          : 'Check the highlighted profile fields.',
      );
      return;
    }

    this.busy.set(true);
    // One after the other. Each answer becomes the stored profile, so after a refusal
    // saving again sends only what is still different.
    concat(...this.changes())
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (profile) => this.profile.set(profile),
        error: (error: unknown) => this.formError.set(this.errors.report(error).message),
        complete: () => {
          this.toast.success('Your profile was saved.', 'Profile');
          this.show(false);
        },
      });
  }

  private changes(): Observable<VolunteerProfileResponseDto>[] {
    const requests: Observable<VolunteerProfileResponseDto>[] = [];
    const photo = this.photo();
    if (photo) {
      requests.push(
        this.api.uploadProfilePhoto(photo).pipe(
          tap(() => this.setPhoto(null)),
          map(({ photoUrl }) => ({ ...this.profile()!, photoUrl })),
        ),
      );
    }
    if (this.profileChanged()) {
      const value = this.form.getRawValue();
      const body: UpdateVolunteerProfileDto = {
        city: value.city.trim() || null,
        dateOfBirth: value.dateOfBirth || null,
        bio: value.bio.trim() || null,
      };
      requests.push(this.api.updateMyProfile(body));
    }
    if (this.skillsChanged()) {
      requests.push(this.api.selectMySkills({ skillIds: [...this.selectedSkills()] }));
    }
    return requests;
  }

  /** The button that was used disappears, so the keyboard continues from the heading. */
  private show(editing: boolean): void {
    this.editing.set(editing);
    this.heading().nativeElement.focus();
  }

  toggleSkill(id: number): void {
    this.selectedSkills.update((ids) =>
      ids.includes(id) ? ids.filter((selected) => selected !== id) : [...ids, id],
    );
  }

  onPhoto(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    // Choosing the same file again must fire another change event.
    input.value = '';
    if (!file) return;
    const error = imageFileError(file);
    this.photoError.set(error);
    this.setPhoto(error ? null : file);
  }

  private setPhoto(file: File | null): void {
    if (this.preview()) URL.revokeObjectURL(this.preview());
    this.photo.set(file);
    this.preview.set(file ? URL.createObjectURL(file) : '');
  }
}
