import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/** F32: reusable validators for event/shift/profile reactive forms. */
export { nonBlank } from './non-blank.validator';

/** Group-level validator requiring end to be strictly after start. */
export function dateOrderValidator(startName: string, endName: string): ValidatorFn {
  return (group: AbstractControl): ValidationErrors | null => {
    const start = group.get(startName)?.value;
    const end = group.get(endName)?.value;
    if (!start || !end) return null;
    const startTime = Date.parse(String(start));
    const endTime = Date.parse(String(end));
    if (!Number.isFinite(startTime) || !Number.isFinite(endTime)) return { invalidDate: true };
    return endTime > startTime ? null : { dateOrder: true };
  };
}

/** Requires a whole number of at least one place. */
export function positiveCapacityValidator(control: AbstractControl): ValidationErrors | null {
  const value = control.value;
  if (value === null || value === undefined || value === '') return null;
  const numeric = Number(value);
  return Number.isInteger(numeric) && numeric >= 1 ? null : { positiveCapacity: true };
}

/** Requires at least one selected skill id for event writes. */
export function requiredSkillsValidator(control: AbstractControl): ValidationErrors | null {
  const value = control.value;
  return Array.isArray(value) && value.length > 0 ? null : { requiredSkills: true };
}
