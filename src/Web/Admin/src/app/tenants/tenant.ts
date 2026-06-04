/** A tenant node in the subtree returned by the BFF (`/api/subtree`). Adjacency via parentId. */
export interface TenantNode {
  id: string;
  name: string;
  type: string;
  parentId: string | null;
  createdAt: string;
}
