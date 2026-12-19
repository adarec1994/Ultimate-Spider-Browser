@tool
extends RefCounted

# FileSystemDock interprets tree metadata as native paths. Keep game:// events
# local, forwarding normal project events to the editor's original listeners.
var _tree: Tree
var _activate: Callable
var _context: Callable
var _originals := {}

func install(tree: Tree, activate: Callable, context: Callable) -> void:
	_tree = tree
	_activate = activate
	_context = context
	_route(&"item_activated", _on_activate)
	_route(&"item_mouse_selected", _on_mouse)
	_route(&"multi_selected", _on_select)

func _route(event: StringName, handler: Callable) -> void:
	var connections := _tree.get_signal_connection_list(event)
	_originals[event] = [handler, connections]
	for connection in connections:
		_tree.disconnect(event, connection.callable)
	_tree.connect(event, handler)

func uninstall() -> void:
	if is_instance_valid(_tree):
		for event in _originals:
			var handler: Callable = _originals[event][0]
			if _tree.is_connected(event, handler):
				_tree.disconnect(event, handler)
			for connection in _originals[event][1]:
				var callback: Callable = connection.callable
				if callback.is_valid() and not _tree.is_connected(event, callback):
					_tree.connect(event, callback, connection.flags)
	_originals.clear()
	_tree = null

func _forward(event: StringName, args: Array) -> void:
	for connection in _originals[event][1]:
		var callback: Callable = connection.callable
		if callback.is_valid():
			if connection.flags & Object.CONNECT_DEFERRED:
				callback.bindv(args).call_deferred()
			else:
				callback.callv(args)

func _mounted(item: TreeItem) -> bool:
	return item != null and str(item.get_metadata(0)).begins_with("game://")

func _on_activate() -> void:
	var item := _tree.get_selected()
	if _mounted(item):
		_activate.call(item)
	else:
		_forward(&"item_activated", [])

func _on_mouse(position: Vector2, button: int) -> void:
	var item := _tree.get_item_at_position(position)
	if _mounted(item):
		if button == MOUSE_BUTTON_RIGHT:
			_context.call(item)
	else:
		_forward(&"item_mouse_selected", [position, button])

func _on_select(item: TreeItem, column: int, selected: bool) -> void:
	if not _mounted(item):
		_forward(&"multi_selected", [item, column, selected])
