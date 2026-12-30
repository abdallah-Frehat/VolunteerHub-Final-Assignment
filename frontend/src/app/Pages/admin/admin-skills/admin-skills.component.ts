import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { EMPTY, Observable, Subject, catchError, finalize, map, startWith, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../../Core/load-state';
import { ToastService } from '../../../Core/Services/toast.service';
import { SkillResponseDto } from '../../../Models';
import { ApiClient } from '../../../Services/api-client';
import { ErrorService } from '../../../Services/error.service';
import { ConfirmDialogComponent } from '../../../Shared/Components/confirm-dialog/confirm-dialog.component';
import { EmptyStateComponent } from '../../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../../Shared/Components/skeleton-list/skeleton-list.component';
import { nonBlank } from '../../../Shared/Valid/validators';

/** F58: create, rename and delete skills. */
@Component({
  selector: 'app-admin-skills',
  imports: [
    ReactiveFormsModule,
    ConfirmDialogComponent,
    EmptyStateComponent,
    SkeletonListComponent,
  ],
  templateUrl: './admin-skills.html',
})
export class AdminSkillsComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  readonly reload$ = new Subject<{ quiet: boolean }>();
  readonly state = signal<LoadState<SkillResponseDto[]>>({ status: 'loading' });

  readonly name = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, nonBlank(), Validators.maxLength(100)],
  });
  /** The skill being renamed; null while adding one. */
  readonly editing = signal<SkillResponseDto | null>(null);
  readonly deleting = signal<SkillResponseDto | null>(null);
  readonly busy = signal(false);
  readonly formError = signal('');
  readonly listError = signal('');

  constructor() {
    this.reload$
      .pipe(
        startWith({ quiet: false }),
        switchMap(({ quiet }) =>
          quiet
            ? this.api.getSkills().pipe(
                map((data): LoadState<SkillResponseDto[]> => ({ status: 'ready', data })),
                catchError(() => EMPTY),
              )
            : this.api.getSkills().pipe(toLoadState(this.errors)),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.state.set(state));
  }

  onEdit(skill: SkillResponseDto): void {
    this.editing.set(skill);
    this.formError.set('');
    this.name.reset(skill.name);
  }

  onCancelEdit(): void {
    this.editing.set(null);
    this.formError.set('');
    this.name.reset();
  }

  onSave(event: Event): void {
    event.preventDefault();
    this.name.markAsTouched();
    this.formError.set('');
    if (this.name.invalid) {
      this.formError.set('Enter a name of 1 to 100 characters.');
      return;
    }
    const body = { name: this.name.value.trim() };
    const editing = this.editing();
    this.run(
      editing ? this.api.updateSkill(editing.id, body) : this.api.createSkill(body),
      (skill) => {
        this.toast.success(`“${skill.name}” was saved.`, 'Skill saved');
        this.onCancelEdit();
      },
      this.formError.set,
    );
  }

  onDelete(): void {
    const skill = this.deleting();
    this.deleting.set(null);
    if (!skill) return;
    this.run(
      this.api.deleteSkill(skill.id),
      () => {
        this.toast.success(`“${skill.name}” was deleted.`, 'Skill deleted');
        if (this.editing()?.id === skill.id) this.onCancelEdit();
      },
      this.listError.set,
    );
  }

  private run<T>(
    request: Observable<T>,
    done: (result: T) => void,
    fail: (message: string) => void,
  ): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.listError.set('');
    request
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => {
          done(result);
          this.reload$.next({ quiet: true });
        },
        error: (error: unknown) => {
          const info = this.errors.report(error);
          fail(info.message);
          // Someone else may have removed it.
          if (info.status === 404) this.reload$.next({ quiet: true });
        },
      });
  }
}
