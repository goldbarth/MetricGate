import { Component, computed, inject } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';

import { Tenants } from '../tenants';

/** Tier depth from the source: Root=1 … Customer=4. Drives the tap colour and the depth gauge. */
const TIER_DEPTH: Record<string, number> = {
  Root: 1,
  Reseller: 2,
  SubReseller: 3,
  Customer: 4,
};

/**
 * Subtree navigation (#175): a breadcrumb plus a recursive tree over the loaded subtree's adjacency
 * list (max three levels). Selecting a node updates the reactive selection in {@link Tenants}, which
 * drives the breadcrumb highlight and the dependent views. The tree itself is not re-fetched on
 * selection — the whole subtree is already loaded.
 *
 * The view reads as a capacity-distribution bus: a conduit rail with elbow "taps", one per tenant.
 * Selecting a node lights the conduit along its ancestor chain ({@link livePath}) — the ceiling chain
 * the plan-inheritance panel then explains. The tree is not re-fetched on selection.
 */
@Component({
  selector: 'app-tenant-nav',
  imports: [NgTemplateOutlet],
  templateUrl: './tenant-nav.html',
  styleUrl: './tenant-nav.css',
})
export class TenantNav {
  protected readonly tenants = inject(Tenants);

  /** Ids on the selected node's ancestor chain (root → selection, inclusive) — the lit conduit. */
  protected readonly livePath = computed(() => new Set(this.tenants.breadcrumb().map((n) => n.id)));

  /** Nodes in the loaded subtree, for the header count. */
  protected readonly nodeCount = computed(() => this.tenants.nodes().length);

  /** Distinct tier levels present in the loaded subtree, for the header count. */
  protected readonly levelCount = computed(
    () => new Set(this.tenants.nodes().map((n) => this.tierDepth(n.type))).size,
  );

  /** Tier depth from the source (Root=1 … Customer=4); unknown types fall back to the deepest rung. */
  tierDepth(type: string): number {
    return TIER_DEPTH[type] ?? 4;
  }
}
