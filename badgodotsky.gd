@tool
extends EditorPlugin

const CSHARP_AUTOLOAD_NAME = "BlueskyCS"
const GDSCRIPT_WRAPPER_NAME = "BlueskyGD"

func _enter_tree():
	# 1. Add the C# background logic engine
	add_autoload_singleton(CSHARP_AUTOLOAD_NAME, "res://addons/badgodotsky/BlueskyCS.tscn")
	# 2. Add the GDScript wrapper so developers can type `BlueskyGD.get_profile_async` with proper autocomplete
	add_autoload_singleton(GDSCRIPT_WRAPPER_NAME, "res://addons/badgodotsky/BlueskyGD.gd")

func _exit_tree():
	remove_autoload_singleton(GDSCRIPT_WRAPPER_NAME)
	remove_autoload_singleton(CSHARP_AUTOLOAD_NAME)
