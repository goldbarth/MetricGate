import { TestBed } from '@angular/core/testing';

import { TenantCreate } from './tenant-create';
import { Tenants } from '../tenants';
import { TenantNode } from '../tenant';

const parent: TenantNode = {
  id: 'p1',
  name: 'Parent',
  type: 'Reseller',
  parentId: null,
  createdAt: '2026-01-01T00:00:00Z',
};

describe('TenantCreate', () => {
  let create: ReturnType<typeof vi.fn>;

  function setup() {
    create = vi.fn();
    const fakeTenants = {
      nodes: () => [parent],
      selectedTenantId: () => 'p1',
      create,
    };
    TestBed.configureTestingModule({
      imports: [TenantCreate],
      providers: [{ provide: Tenants, useValue: fakeTenants as unknown as Tenants }],
    });
    return TestBed.createComponent(TenantCreate);
  }

  it('submits the entered values (parent defaulted to the selected node)', async () => {
    const fixture = setup();
    create.mockResolvedValue(null);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const nameInput = el.querySelector('input')!;
    nameInput.value = 'New Co';
    nameInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(create).toHaveBeenCalledWith({ name: 'New Co', type: 'Customer', parentId: 'p1' });
  });

  it('surfaces a form-level error from the backend', async () => {
    const fixture = setup();
    create.mockResolvedValue({ formError: 'You are not allowed to create a tenant here.' });
    fixture.detectChanges();

    (fixture.nativeElement as HTMLElement).querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();

    const alert = (fixture.nativeElement as HTMLElement).querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('not allowed');
  });
});
