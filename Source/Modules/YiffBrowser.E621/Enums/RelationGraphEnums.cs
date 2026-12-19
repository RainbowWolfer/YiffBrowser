namespace YiffBrowser.E621.Enums;

public enum RelationGraphOrientation {
	TopDown = 0,
	LeftRight = 1,
}

public enum RelationNodeRole {
	Current,
	CurrentRoot,
	Root,
	Parent,
	Ancestor,
	Sibling,
	Child,
	Descendant,
	Related,
}
