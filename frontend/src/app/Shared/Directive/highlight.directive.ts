import { Directive, ElementRef, HostListener, Renderer2 } from '@angular/core';

/** Small reusable focus/pointer directive (F18), following the LMS Shared/Directive area. */
@Directive({
  selector: '[appHighlight]',
})
export class HighlightDirective {
  constructor(
    private readonly element: ElementRef<HTMLElement>,
    private readonly renderer: Renderer2,
  ) {}

  @HostListener('focus')
  @HostListener('mouseenter')
  onActivate(): void {
    this.renderer.addClass(this.element.nativeElement, 'is-highlighted');
  }

  @HostListener('blur')
  @HostListener('mouseleave')
  onDeactivate(): void {
    this.renderer.removeClass(this.element.nativeElement, 'is-highlighted');
  }
}
