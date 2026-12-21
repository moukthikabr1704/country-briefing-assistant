import { DomSanitizer } from '@angular/platform-browser';
import { SecurityContext } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';
import { citedNumbers, renderAnswer } from './markdown';

/** Renders through Angular's sanitizer, as [innerHTML] does. */
function render(text: string, references = 2): HTMLElement {
  const element = document.createElement('div');
  element.innerHTML = TestBed.inject(DomSanitizer).sanitize(SecurityContext.HTML, renderAnswer(text, references))!;
  return element;
}

describe('renderAnswer', () => {
  it('renders basic Markdown below the page headings', () => {
    const el = render('# Jobs\n\n- **Start** small');
    expect(el.querySelector('h4')?.textContent).toBe('Jobs');
    expect(el.querySelector('li strong')?.textContent).toBe('Start');
  });

  it('links citations that exist and leaves the rest as text', () => {
    const el = render('Rates are 27% [1][2], or so [7].');
    expect([...el.querySelectorAll('a.citation')].map((a) => a.getAttribute('href'))).toEqual(['#reference-1', '#reference-2']);
    expect(el.textContent).toContain('[7]');
  });

  it('shows raw HTML as text and never loads or links to a URL the model chose', () => {
    const el = render(
      '<img src=x onerror=alert(1)> <script>alert(1)</script> ![pic](https://evil.test/?q=1) [click](javascript:alert(1)) https://evil.test',
    );
    expect(el.querySelector('img, script, a')).toBeNull();
    expect(el.textContent).toContain('<script>');
    expect(el.textContent).toContain('click (javascript:alert(1))');
  });
});

it('citedNumbers lists each number once', () => {
  expect([...citedNumbers('a [2] b [1][2]')]).toEqual([2, 1]);
});
