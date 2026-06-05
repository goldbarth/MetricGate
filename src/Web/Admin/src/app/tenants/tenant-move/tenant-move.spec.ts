import { TestBed } from '@angular/core/testing';

import { TenantMove } from './tenant-move';
import { Tenants } from '../tenants';
import { TenantNode } from '../tenant';

const reseller: TenantNode = {
  id: 'r1',
  name: 'Reseller',
  type: 'Reseller',
  parentId: null,
  createdAt: '2026-01-01T00:00:00Z',
};

const moved: TenantNode = {
  id: 'c1',
  name: 'Customer',
  type: 'Customer',
  parentId: 'r1',
  createdAt: '2026-01-01T00:00:00Z',
};

const target: TenantNode = {
  id: 'sr1',
  name: 'SubReseller',
  type: 'SubReseller',
  parentId: 'r1',
  createdAt: '2026-01-01T00:00:00Z',
};

describe('TenantMove', () => {
  let move: ReturnType<typeof vi.fn>;

  function setup() {
    move = vi.fn();
    const fakeTenants = {
      nodes: () => [reseller, moved, target],
      selectedTenantId: () => 'c1',
      move,
    };
    TestBed.configureTestingModule({
      imports: [TenantMove],
      providers: [{ provide: Tenants, useValue: fakeTenants as unknown as Tenants }],
    });
    return TestBed.createComponent(TenantMove);
  }

  it('submits the selected tenant id and the chosen new parent', async () => {
    const fixture = setup();
    move.mockResolvedValue(null);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const select = el.querySelector('select')!;
    select.value = 'sr1';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(move).toHaveBeenCalledWith('c1', { newParentId: 'sr1' });
  });

  it('excludes the moved tenant from the candidate parents', () => {
    const fixture = setup();
    fixture.detectChanges();

    const options = (fixture.nativeElement as HTMLElement).querySelectorAll('option');
    const values = Array.from(options).map((o) => (o as HTMLOptionElement).value);
    expect(values).not.toContain('c1');
    expect(values).toContain('sr1');
  });

  it('surfaces a form-level error from the backend', async () => {
    const fixture = setup();
    move.mockResolvedValue({ formError: 'That parent would create a cycle.' });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const select = el.querySelector('select')!;
    select.value = 'sr1';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();

    const alert = el.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('cycle');
  });
});
