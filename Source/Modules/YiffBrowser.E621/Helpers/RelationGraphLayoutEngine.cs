using System.Windows;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

public sealed record RelationNodeRoleInfo(
	RelationNodeRole Role,
	string BadgeText,
	bool IsOnSeedLineage,
	int? ParentPostId,
	IReadOnlyList<int> ChildPostIds
);

public sealed record RelationNodeLayoutSlot(
	RelationTreeNode TreeNode,
	double X,
	double Y,
	RelationNodeRole Role,
	string BadgeText,
	bool IsOnSeedLineage,
	int? ParentPostId,
	IReadOnlyList<int> ChildPostIds
);

public sealed record RelationEdgeLayoutSlot(
	int FromPostId,
	int ToPostId,
	Point From,
	Point To,
	bool IsLineageEdge,
	Geometry Geometry
);

public sealed record RelationGraphLayoutResult(
	IReadOnlyList<RelationNodeLayoutSlot> Nodes,
	IReadOnlyList<RelationEdgeLayoutSlot> Edges,
	double GraphWidth,
	double GraphHeight,
	int MaxDepth
);

public static class RelationGraphLayoutEngine {
	public const double NodeWidth = 140;
	public const double NodeHeight = 166;
	public const double CrossGap = 22;
	public const double LevelGap = 52;
	public const double CanvasMargin = 24;

	public static Dictionary<int, RelationNodeRoleInfo> ComputeRoles(RelationTreeNode root, int seedId) {
		Dictionary<int, int?> parentById = [];
		Dictionary<int, int> depthById = [];
		Dictionary<int, List<int>> childrenById = [];
		Dictionary<int, RelationTreeNode> nodeById = [];

		void IndexTree(RelationTreeNode node, int? parentId) {
			int id = node.Post.ID;
			nodeById[id] = node;
			parentById[id] = parentId;
			depthById[id] = node.Depth;
			List<int> childIds = [];
			childrenById[id] = childIds;
			foreach (RelationTreeNode child in node.Children) {
				childIds.Add(child.Post.ID);
				IndexTree(child, id);
			}
		}

		IndexTree(root, null);

		HashSet<int> lineageIds = [];
		if (parentById.ContainsKey(seedId)) {
			int? cursor = seedId;
			while (cursor is int cid && lineageIds.Add(cid)) {
				cursor = parentById.GetValueOrDefault(cid);
			}
		}

		int? seedParentId = parentById.GetValueOrDefault(seedId);
		int seedDepth = depthById.GetValueOrDefault(seedId, 0);

		HashSet<int> seedChildIds = [];
		HashSet<int> seedDescendantIds = [];
		if (nodeById.TryGetValue(seedId, out RelationTreeNode? seedNode)) {
			foreach (RelationTreeNode child in seedNode.Children) {
				seedChildIds.Add(child.Post.ID);
				CollectDescendants(child, seedDescendantIds);
			}
		}

		Dictionary<int, RelationNodeRoleInfo> roles = [];
		LocalizationService loc = LocalizationService.Instance;
		foreach ((int id, RelationTreeNode node) in nodeById) {
			RelationNodeRole role;
			string badge;

			if (id == seedId) {
				if (node.Depth == 0 && node.Children.Count > 0) {
					role = RelationNodeRole.CurrentRoot;
					badge = loc.GetString(LocKeys.E621_RelationsGraph_RoleCurrentRoot);
				} else {
					role = RelationNodeRole.Current;
					badge = loc.GetString(LocKeys.E621_RelationsGraph_RoleCurrent);
				}
			} else if (seedParentId == id) {
				role = RelationNodeRole.Parent;
				badge = node.Depth == 0
					? loc.GetString(LocKeys.E621_RelationsGraph_RoleParentRoot)
					: loc.GetString(LocKeys.E621_RelationsGraph_RoleParent);
			} else if (lineageIds.Contains(id)) {
				role = RelationNodeRole.Ancestor;
				int delta = seedDepth - node.Depth;
				badge = node.Depth == 0
					? loc.Format(LocKeys.E621_RelationsGraph_RoleRootDelta, seedDepth)
					: loc.Format(LocKeys.E621_RelationsGraph_RoleAncestorDelta, delta);
			} else if (node.Depth == 0) {
				role = RelationNodeRole.Root;
				badge = loc.GetString(LocKeys.E621_RelationsGraph_RoleRoot);
			} else if (seedParentId != null && parentById.GetValueOrDefault(id) == seedParentId) {
				role = RelationNodeRole.Sibling;
				badge = loc.GetString(LocKeys.E621_RelationsGraph_RoleSibling);
			} else if (seedChildIds.Contains(id)) {
				role = RelationNodeRole.Child;
				badge = loc.GetString(LocKeys.E621_RelationsGraph_RoleChild);
			} else if (seedDescendantIds.Contains(id)) {
				role = RelationNodeRole.Descendant;
				badge = loc.Format(LocKeys.E621_RelationsGraph_RoleDescendantDelta, node.Depth - seedDepth);
			} else {
				role = RelationNodeRole.Related;
				badge = loc.Format(LocKeys.E621_RelationsGraph_RoleBranchDepth, node.Depth);
			}

			roles[id] = new RelationNodeRoleInfo(
				role,
				badge,
				lineageIds.Contains(id),
				parentById.GetValueOrDefault(id),
				childrenById[id]
			);
		}

		return roles;
	}

	private static void CollectDescendants(RelationTreeNode parent, HashSet<int> result) {
		foreach (RelationTreeNode child in parent.Children) {
			if (result.Add(child.Post.ID)) {
				CollectDescendants(child, result);
			}
		}
	}

	public static RelationGraphLayoutResult BuildLayout(
		RelationTreeNode? root,
		int seedId,
		RelationGraphOrientation orientation
	) {
		if (root == null) {
			return new RelationGraphLayoutResult([], [], 0, 0, 0);
		}

		Dictionary<int, RelationNodeRoleInfo> roles = ComputeRoles(root, seedId);
		Dictionary<RelationTreeNode, double> spans = [];
		bool isTopDown = orientation == RelationGraphOrientation.TopDown;
		double nodeCross = isTopDown ? NodeWidth : NodeHeight;
		double nodeLevel = isTopDown ? NodeHeight : NodeWidth;

		double Measure(RelationTreeNode node) {
			if (node.Children.Count == 0) {
				return spans[node] = nodeCross;
			}

			double total = node.Children.Sum(Measure) + (CrossGap * (node.Children.Count - 1));
			return spans[node] = Math.Max(total, nodeCross);
		}

		Measure(root);

		List<RelationNodeLayoutSlot> nodes = [];
		List<RelationEdgeLayoutSlot> edges = [];
		int maxDepth = 0;

		void Place(RelationTreeNode node, double crossStart, double levelStart) {
			double nodeCrossPos = crossStart + ((spans[node] - nodeCross) / 2);
			double x = isTopDown ? nodeCrossPos : levelStart;
			double y = isTopDown ? levelStart : nodeCrossPos;
			RelationNodeRoleInfo roleInfo = roles[node.Post.ID];

			nodes.Add(new RelationNodeLayoutSlot(
				node,
				x,
				y,
				roleInfo.Role,
				roleInfo.BadgeText,
				roleInfo.IsOnSeedLineage,
				roleInfo.ParentPostId,
				roleInfo.ChildPostIds
			));

			if (node.Depth > maxDepth) {
				maxDepth = node.Depth;
			}

			double childCrossStart = crossStart;
			double childLevelStart = levelStart + nodeLevel + LevelGap;

			foreach (RelationTreeNode child in node.Children) {
				double childCrossPos = childCrossStart + ((spans[child] - nodeCross) / 2);
				Point from;
				Point to;
				if (isTopDown) {
					from = new Point(x + (NodeWidth / 2), y + NodeHeight);
					to = new Point(childCrossPos + (NodeWidth / 2), childLevelStart);
				} else {
					from = new Point(x + NodeWidth, y + (NodeHeight / 2));
					to = new Point(childLevelStart, childCrossPos + (NodeHeight / 2));
				}

				RelationNodeRoleInfo childRole = roles[child.Post.ID];
				bool isLineageEdge = roleInfo.IsOnSeedLineage && childRole.IsOnSeedLineage;
				edges.Add(new RelationEdgeLayoutSlot(
					node.Post.ID,
					child.Post.ID,
					from,
					to,
					isLineageEdge,
					CreateEdgeGeometry(from, to, orientation)
				));

				Place(child, childCrossStart, childLevelStart);
				childCrossStart += spans[child] + CrossGap;
			}
		}

		Place(root, CanvasMargin, CanvasMargin);

		double graphWidth = nodes.Max(n => n.X + NodeWidth) + CanvasMargin;
		double graphHeight = nodes.Max(n => n.Y + NodeHeight) + CanvasMargin;
		return new RelationGraphLayoutResult(nodes, edges, graphWidth, graphHeight, maxDepth);
	}

	public static Geometry CreateEdgeGeometry(Point from, Point to, RelationGraphOrientation orientation) {
		PathFigure curve = new() { StartPoint = from, IsClosed = false, IsFilled = false };
		PathFigure arrow = new() { IsClosed = false, IsFilled = false };

		if (orientation == RelationGraphOrientation.TopDown) {
			double midY = (from.Y + to.Y) / 2;
			curve.Segments.Add(new BezierSegment(
				new Point(from.X, midY),
				new Point(to.X, midY),
				to,
				isStroked: true
			));
			arrow.StartPoint = new Point(to.X - 4.5, to.Y - 6.5);
			arrow.Segments.Add(new LineSegment(new Point(to.X, to.Y - 0.5), isStroked: true));
			arrow.Segments.Add(new LineSegment(new Point(to.X + 4.5, to.Y - 6.5), isStroked: true));
		} else {
			double midX = (from.X + to.X) / 2;
			curve.Segments.Add(new BezierSegment(
				new Point(midX, from.Y),
				new Point(midX, to.Y),
				to,
				isStroked: true
			));
			arrow.StartPoint = new Point(to.X - 6.5, to.Y - 4.5);
			arrow.Segments.Add(new LineSegment(new Point(to.X - 0.5, to.Y), isStroked: true));
			arrow.Segments.Add(new LineSegment(new Point(to.X - 6.5, to.Y + 4.5), isStroked: true));
		}

		PathGeometry geometry = new();
		geometry.Figures.Add(curve);
		geometry.Figures.Add(arrow);
		geometry.Freeze();
		return geometry;
	}

	public static int FindDirectionalTarget(
		IReadOnlyList<RelationNodeLayoutSlot> nodes,
		int currentPostId,
		NavDirection direction,
		RelationGraphOrientation orientation
	) {
		if (nodes.Count == 0) {
			return -1;
		}

		RelationNodeLayoutSlot? current = null;
		Dictionary<int, RelationNodeLayoutSlot> byId = new(nodes.Count);
		foreach (RelationNodeLayoutSlot slot in nodes) {
			int id = slot.TreeNode.Post.ID;
			byId[id] = slot;
			if (id == currentPostId) {
				current = slot;
			}
		}

		if (current == null) {
			return -1;
		}

		bool isTopDown = orientation == RelationGraphOrientation.TopDown;
		bool moveTowardParent = isTopDown ? direction == NavDirection.Up : direction == NavDirection.Left;
		bool moveTowardChild = isTopDown ? direction == NavDirection.Down : direction == NavDirection.Right;
		bool moveCrossPrev = isTopDown ? direction == NavDirection.Left : direction == NavDirection.Up;

		if (moveTowardParent) {
			if (current.ParentPostId is int pid && byId.ContainsKey(pid)) {
				return pid;
			}

			return FindBestFallbackByDepth(nodes, current, deeper: false, isTopDown);
		}

		if (moveTowardChild) {
			if (current.ChildPostIds.Count > 0) {
				RelationNodeLayoutSlot? bestChild = null;
				double bestCrossDist = double.MaxValue;
				double currentCenter = isTopDown ? current.X + (NodeWidth / 2) : current.Y + (NodeHeight / 2);

				foreach (int childId in current.ChildPostIds) {
					if (!byId.TryGetValue(childId, out RelationNodeLayoutSlot? child)) {
						continue;
					}

					double childCenter = isTopDown ? child.X + (NodeWidth / 2) : child.Y + (NodeHeight / 2);
					double dist = Math.Abs(childCenter - currentCenter);
					bool isBetter = bestChild == null
						|| dist < bestCrossDist - 0.5
						|| (Math.Abs(dist - bestCrossDist) <= 0.5 && PreferNode(child, bestChild, isTopDown));
					if (isBetter) {
						bestChild = child;
						bestCrossDist = dist;
					}
				}

				if (bestChild != null) {
					return bestChild.TreeNode.Post.ID;
				}
			}

			return FindBestFallbackByDepth(nodes, current, deeper: true, isTopDown);
		}

		// Cross-axis movement (Left/Right in TopDown, Up/Down in LeftRight).
		double curCross = isTopDown ? current.X : current.Y;
		double curLevel = isTopDown ? current.Y : current.X;
		int curDepth = current.TreeNode.Depth;

		RelationNodeLayoutSlot? sameDepthBest = null;
		double sameDepthBestCross = moveCrossPrev ? double.MinValue : double.MaxValue;

		foreach (RelationNodeLayoutSlot candidate in nodes) {
			if (candidate.TreeNode.Depth != curDepth || candidate.TreeNode.Post.ID == currentPostId) {
				continue;
			}

			double candCross = isTopDown ? candidate.X : candidate.Y;
			if (moveCrossPrev) {
				if (candCross < curCross - 0.5 && candCross > sameDepthBestCross) {
					sameDepthBestCross = candCross;
					sameDepthBest = candidate;
				}
			} else {
				if (candCross > curCross + 0.5 && candCross < sameDepthBestCross) {
					sameDepthBestCross = candCross;
					sameDepthBest = candidate;
				}
			}
		}

		if (sameDepthBest != null) {
			return sameDepthBest.TreeNode.Post.ID;
		}

		double threshold = (isTopDown ? NodeWidth : NodeHeight) * 0.25;
		RelationNodeLayoutSlot? fallbackBest = null;
		double fallbackBestScore = double.MaxValue;

		foreach (RelationNodeLayoutSlot candidate in nodes) {
			if (candidate.TreeNode.Post.ID == currentPostId) {
				continue;
			}

			double candCross = isTopDown ? candidate.X : candidate.Y;
			double candLevel = isTopDown ? candidate.Y : candidate.X;
			bool validSide = moveCrossPrev ? candCross < curCross - threshold : candCross > curCross + threshold;
			if (!validSide) {
				continue;
			}

			double score = Math.Abs(candCross - curCross) + (Math.Abs(candLevel - curLevel) * 1.35);
			if (score < fallbackBestScore) {
				fallbackBestScore = score;
				fallbackBest = candidate;
			}
		}

		return fallbackBest?.TreeNode.Post.ID ?? -1;
	}

	private static int FindBestFallbackByDepth(
		IReadOnlyList<RelationNodeLayoutSlot> nodes,
		RelationNodeLayoutSlot current,
		bool deeper,
		bool isTopDown
	) {
		double curCross = isTopDown ? current.X : current.Y;
		double curLevel = isTopDown ? current.Y : current.X;
		int curDepth = current.TreeNode.Depth;
		RelationNodeLayoutSlot? best = null;
		double bestScore = double.MaxValue;

		foreach (RelationNodeLayoutSlot candidate in nodes) {
			if (deeper ? candidate.TreeNode.Depth <= curDepth : candidate.TreeNode.Depth >= curDepth) {
				continue;
			}

			double candCross = isTopDown ? candidate.X : candidate.Y;
			double candLevel = isTopDown ? candidate.Y : candidate.X;
			double score = (Math.Abs(candCross - curCross) * 1.5) + Math.Abs(candLevel - curLevel);
			if (score < bestScore) {
				bestScore = score;
				best = candidate;
			}
		}

		return best?.TreeNode.Post.ID ?? -1;
	}

	private static bool PreferNode(RelationNodeLayoutSlot candidate, RelationNodeLayoutSlot existing, bool isTopDown) {
		bool candPriority = candidate.Role is RelationNodeRole.Current or RelationNodeRole.CurrentRoot || candidate.IsOnSeedLineage;
		bool existPriority = existing.Role is RelationNodeRole.Current or RelationNodeRole.CurrentRoot || existing.IsOnSeedLineage;
		if (candPriority != existPriority) {
			return candPriority;
		}

		double candCross = isTopDown ? candidate.X : candidate.Y;
		double existCross = isTopDown ? existing.X : existing.Y;
		return candCross < existCross;
	}
}
