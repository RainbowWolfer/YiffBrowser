using Xunit;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Tests;

public class RelationsGraphTests {
	private static RelationTreeNode MakeNode(int id, int depth, int seedId, params RelationTreeNode[] children) {
		RelationTreeNode node = new() {
			Post = new E621Post { ID = id, Rating = E621Rating.Safe },
			Depth = depth,
			IsSeed = id == seedId,
		};
		node.Children.AddRange(children);
		return node;
	}

	[Fact]
	public void ComputeRoles_RootIsSeed_LabelsCurrentRootAndChildrenAndDescendants() {
		RelationTreeNode grandChild = MakeNode(103, depth: 2, seedId: 100);
		RelationTreeNode childA = MakeNode(101, depth: 1, seedId: 100, grandChild);
		RelationTreeNode childB = MakeNode(102, depth: 1, seedId: 100);
		RelationTreeNode root = MakeNode(100, depth: 0, seedId: 100, childA, childB);

		Dictionary<int, RelationNodeRoleInfo> roles = RelationGraphLayoutEngine.ComputeRoles(root, seedId: 100);

		Assert.Equal(RelationNodeRole.CurrentRoot, roles[100].Role);
		Assert.Equal("Current · Root", roles[100].BadgeText);
		Assert.True(roles[100].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Child, roles[101].Role);
		Assert.Equal("Child", roles[101].BadgeText);
		Assert.False(roles[101].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Child, roles[102].Role);
		Assert.Equal("Child", roles[102].BadgeText);

		Assert.Equal(RelationNodeRole.Descendant, roles[103].Role);
		Assert.Equal("Descendant · +2", roles[103].BadgeText);
	}

	[Fact]
	public void ComputeRoles_DeepNodeIsSeed_LabelsAncestorsParentSiblingChildAndBranch() {
		// Tree:
		// 1 (d0, Root)
		// ├── 2 (d1, Ancestor)
		// │   ├── 3 (d2, Parent)
		// │   │   ├── 4 (d3, Current / seed)
		// │   │   │   └── 6 (d4, Child)
		// │   │   └── 5 (d3, Sibling)
		// └── 7 (d1, Branch)
		//     └── 8 (d2, Branch)
		RelationTreeNode n6 = MakeNode(6, depth: 4, seedId: 4);
		RelationTreeNode n4 = MakeNode(4, depth: 3, seedId: 4, n6);
		RelationTreeNode n5 = MakeNode(5, depth: 3, seedId: 4);
		RelationTreeNode n3 = MakeNode(3, depth: 2, seedId: 4, n4, n5);
		RelationTreeNode n2 = MakeNode(2, depth: 1, seedId: 4, n3);
		RelationTreeNode n8 = MakeNode(8, depth: 2, seedId: 4);
		RelationTreeNode n7 = MakeNode(7, depth: 1, seedId: 4, n8);
		RelationTreeNode n1 = MakeNode(1, depth: 0, seedId: 4, n2, n7);

		Dictionary<int, RelationNodeRoleInfo> roles = RelationGraphLayoutEngine.ComputeRoles(n1, seedId: 4);

		Assert.Equal(RelationNodeRole.Ancestor, roles[1].Role);
		Assert.Equal("Root · -3", roles[1].BadgeText);
		Assert.True(roles[1].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Ancestor, roles[2].Role);
		Assert.Equal("Ancestor · -2", roles[2].BadgeText);
		Assert.True(roles[2].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Parent, roles[3].Role);
		Assert.Equal("Parent", roles[3].BadgeText);
		Assert.True(roles[3].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Current, roles[4].Role);
		Assert.Equal("Current", roles[4].BadgeText);
		Assert.True(roles[4].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Sibling, roles[5].Role);
		Assert.Equal("Sibling", roles[5].BadgeText);
		Assert.False(roles[5].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Child, roles[6].Role);
		Assert.Equal("Child", roles[6].BadgeText);
		Assert.False(roles[6].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Related, roles[7].Role);
		Assert.Equal("Branch · d1", roles[7].BadgeText);
		Assert.False(roles[7].IsOnSeedLineage);

		Assert.Equal(RelationNodeRole.Related, roles[8].Role);
		Assert.Equal("Branch · d2", roles[8].BadgeText);
	}

	[Fact]
	public void ComputeRoles_DirectChildIsSeed_LabelsRootAsParentRoot() {
		RelationTreeNode child = MakeNode(20, depth: 1, seedId: 20);
		RelationTreeNode root = MakeNode(10, depth: 0, seedId: 20, child);

		Dictionary<int, RelationNodeRoleInfo> roles = RelationGraphLayoutEngine.ComputeRoles(root, seedId: 20);

		Assert.Equal(RelationNodeRole.Parent, roles[10].Role);
		Assert.Equal("Parent · Root", roles[10].BadgeText);
		Assert.Equal(RelationNodeRole.Current, roles[20].Role);
		Assert.Equal("Current", roles[20].BadgeText);
	}

	[Fact]
	public void BuildLayout_TopDownAndLeftRight_ProducesNonOverlappingNodesAndLineageEdgesInDfsOrder() {
		RelationTreeNode c1a = MakeNode(111, depth: 2, seedId: 111);
		RelationTreeNode c1 = MakeNode(11, depth: 1, seedId: 111, c1a);
		RelationTreeNode c2 = MakeNode(12, depth: 1, seedId: 111);
		RelationTreeNode root = MakeNode(1, depth: 0, seedId: 111, c1, c2);

		RelationGraphLayoutResult td = RelationGraphLayoutEngine.BuildLayout(root, seedId: 111, RelationGraphOrientation.TopDown);
		RelationGraphLayoutResult lr = RelationGraphLayoutEngine.BuildLayout(root, seedId: 111, RelationGraphOrientation.LeftRight);

		Assert.Equal([1, 11, 111, 12], td.Nodes.Select(n => n.TreeNode.Post.ID).ToArray());
		Assert.Equal([1, 11, 111, 12], lr.Nodes.Select(n => n.TreeNode.Post.ID).ToArray());
		Assert.Equal(2, td.MaxDepth);
		Assert.Equal(2, lr.MaxDepth);

		// TopDown expands vertically with depth; LeftRight expands horizontally with depth.
		Assert.True(td.Nodes[1].Y > td.Nodes[0].Y);
		Assert.True(td.Nodes[2].Y > td.Nodes[1].Y);
		Assert.True(lr.Nodes[1].X > lr.Nodes[0].X);
		Assert.True(lr.Nodes[2].X > lr.Nodes[1].X);
		Assert.True(td.Nodes[3].X > td.Nodes[1].X);
		Assert.True(lr.Nodes[3].Y > lr.Nodes[1].Y);

		// No overlapping node rectangles.
		foreach (RelationGraphLayoutResult layout in new[] { td, lr }) {
			Assert.True(layout.GraphWidth > 0);
			Assert.True(layout.GraphHeight > 0);
			for (int i = 0; i < layout.Nodes.Count; i++) {
				System.Windows.Rect a = new(layout.Nodes[i].X, layout.Nodes[i].Y, RelationGraphLayoutEngine.NodeWidth, RelationGraphLayoutEngine.NodeHeight);
				for (int j = i + 1; j < layout.Nodes.Count; j++) {
					System.Windows.Rect b = new(layout.Nodes[j].X, layout.Nodes[j].Y, RelationGraphLayoutEngine.NodeWidth, RelationGraphLayoutEngine.NodeHeight);
					Assert.False(a.IntersectsWith(b), $"Nodes {layout.Nodes[i].TreeNode.Post.ID} and {layout.Nodes[j].TreeNode.Post.ID} overlap.");
				}
			}
			Assert.All(layout.Edges, e => Assert.True(e.Geometry.IsFrozen));
		}

		// Lineage edges: 1->11 and 11->111 are lineage; 1->12 is not.
		Assert.True(td.Edges.Single(e => e.FromPostId == 1 && e.ToPostId == 11).IsLineageEdge);
		Assert.True(td.Edges.Single(e => e.FromPostId == 11 && e.ToPostId == 111).IsLineageEdge);
		Assert.False(td.Edges.Single(e => e.FromPostId == 1 && e.ToPostId == 12).IsLineageEdge);
	}

	[Fact]
	public void FindDirectionalTarget_TopDownAndLeftRight_NavigatesParentChildSiblingsAndFallback() {
		// Tree:
		// 1 (d0)
		// ├── 10 (d1)
		// │   └── 100 (d2)
		// └── 20 (d1)
		RelationTreeNode n100 = MakeNode(100, depth: 2, seedId: 10);
		RelationTreeNode n10 = MakeNode(10, depth: 1, seedId: 10, n100);
		RelationTreeNode n20 = MakeNode(20, depth: 1, seedId: 10);
		RelationTreeNode n1 = MakeNode(1, depth: 0, seedId: 10, n10, n20);

		RelationGraphLayoutResult td = RelationGraphLayoutEngine.BuildLayout(n1, seedId: 10, RelationGraphOrientation.TopDown);
		Assert.Equal(1, RelationGraphLayoutEngine.FindDirectionalTarget(td.Nodes, 10, NavDirection.Up, RelationGraphOrientation.TopDown));
		Assert.Equal(100, RelationGraphLayoutEngine.FindDirectionalTarget(td.Nodes, 10, NavDirection.Down, RelationGraphOrientation.TopDown));
		Assert.Equal(20, RelationGraphLayoutEngine.FindDirectionalTarget(td.Nodes, 10, NavDirection.Right, RelationGraphOrientation.TopDown));
		Assert.Equal(10, RelationGraphLayoutEngine.FindDirectionalTarget(td.Nodes, 20, NavDirection.Left, RelationGraphOrientation.TopDown));
		// Leaf 20 moving Down falls back to deeper node 100
		Assert.Equal(100, RelationGraphLayoutEngine.FindDirectionalTarget(td.Nodes, 20, NavDirection.Down, RelationGraphOrientation.TopDown));
		// Root 1 moving Up has no target
		Assert.Equal(-1, RelationGraphLayoutEngine.FindDirectionalTarget(td.Nodes, 1, NavDirection.Up, RelationGraphOrientation.TopDown));

		RelationGraphLayoutResult lr = RelationGraphLayoutEngine.BuildLayout(n1, seedId: 10, RelationGraphOrientation.LeftRight);
		Assert.Equal(1, RelationGraphLayoutEngine.FindDirectionalTarget(lr.Nodes, 10, NavDirection.Left, RelationGraphOrientation.LeftRight));
		Assert.Equal(100, RelationGraphLayoutEngine.FindDirectionalTarget(lr.Nodes, 10, NavDirection.Right, RelationGraphOrientation.LeftRight));
		Assert.Equal(20, RelationGraphLayoutEngine.FindDirectionalTarget(lr.Nodes, 10, NavDirection.Down, RelationGraphOrientation.LeftRight));
		Assert.Equal(10, RelationGraphLayoutEngine.FindDirectionalTarget(lr.Nodes, 20, NavDirection.Up, RelationGraphOrientation.LeftRight));
		// Leaf 20 moving Right falls back to deeper node 100
		Assert.Equal(100, RelationGraphLayoutEngine.FindDirectionalTarget(lr.Nodes, 20, NavDirection.Right, RelationGraphOrientation.LeftRight));
		// Root 1 moving Left has no target
		Assert.Equal(-1, RelationGraphLayoutEngine.FindDirectionalTarget(lr.Nodes, 1, NavDirection.Left, RelationGraphOrientation.LeftRight));
	}
}
