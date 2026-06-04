import { Component, inject } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';

import { Tenants } from '../tenants';

/**
 * Subtree navigation (#175): a breadcrumb plus a recursive tree over the loaded subtree's adjacency
 * list (max three levels). Selecting a node updates the reactive selection in {@link Tenants}, which
 * drives the breadcrumb highlight and the dependent views. The tree itself is not re-fetched on
 * selection — the whole subtree is already loaded.
 */
@Component({
  selector: 'app-tenant-nav',
  imports: [NgTemplateOutlet],
  templateUrl: './tenant-nav.html',
  styleUrl: './tenant-nav.css',
})
export class TenantNav {
  protected readonly tenants = inject(Tenants);
}
