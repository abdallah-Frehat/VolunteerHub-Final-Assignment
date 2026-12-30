import { AbstractControl, NG_VALIDATORS, ValidationErrors, Validator, ValidatorFn } from '@angular/forms';
import { Directive } from '@angular/core';

/** Reusable validator utility (Shared/Valid convention from the LMS reference). */
export function nonBlank(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = control.value;
    if (value === null || value === undefined) return null;
    return String(value).trim().length > 0 ? null : { nonBlank: true };
  };
}

/** Template-driven adapter used by the local Stage 2 form (F16). */
@Directive({
  selector: '[appNonBlank]',
  providers: [{ provide: NG_VALIDATORS, useExisting: NonBlankDirective, multi: true }],
})
export class NonBlankDirective implements Validator {
  private readonly validator = nonBlank();

  validate(control: AbstractControl): ValidationErrors | null {
    return this.validator(control);
  }
}
