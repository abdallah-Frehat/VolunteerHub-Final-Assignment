import { FormControl, FormGroup } from '@angular/forms';
import {
  dateOrderValidator,
  positiveCapacityValidator,
  requiredSkillsValidator,
} from './validators';

describe('F32 reusable reactive form validators', () => {
  it('requires end to be strictly after start at the group level', () => {
    const group = new FormGroup(
      {
        start: new FormControl('2027-03-01T10:00'),
        end: new FormControl('2027-03-01T09:00'),
      },
      { validators: [dateOrderValidator('start', 'end')] },
    );
    expect(group.hasError('dateOrder')).toBe(true);
    group.controls.end.setValue('2027-03-01T11:00');
    expect(group.errors).toBeNull();
  });

  it('accepts only positive whole capacities', () => {
    expect(positiveCapacityValidator(new FormControl('5'))).toBeNull();
    expect(positiveCapacityValidator(new FormControl(1))).toBeNull();
    expect(positiveCapacityValidator(new FormControl('0'))).toEqual({ positiveCapacity: true });
    expect(positiveCapacityValidator(new FormControl('1.5'))).toEqual({ positiveCapacity: true });
    expect(positiveCapacityValidator(new FormControl('-2'))).toEqual({ positiveCapacity: true });
  });

  it('requires at least one skill id', () => {
    expect(requiredSkillsValidator(new FormControl([]))).toEqual({ requiredSkills: true });
    expect(requiredSkillsValidator(new FormControl([2]))).toBeNull();
  });
});
