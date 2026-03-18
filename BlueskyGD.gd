extends Node

## A GDScript wrapper for the BadGodotSky C# Addon.
## Provides statically typed autocomplete and allows safe access
## to the Bluesky API without Godot 4 editor parsing errors.

var _internal_agent: Node

## Emitted when the authentication state changes.
signal login_state_changed(state: int, message: String)
## Emitted when authentication succeeds.
signal login_succeeded
## Emitted when authentication fails.
signal login_failed(error_message: String)
## Emitted when the user logs out.
signal logged_out

func _ready() -> void:
	# Fetch the C# Autoload securely at runtime
	_internal_agent = get_node("/root/BlueskyCS")
	
	if is_instance_valid(_internal_agent):
		# Connect the C# signals to this wrapper's GDScript signals
		_internal_agent.connect("LoginStateChanged", _on_login_state_changed)
		_internal_agent.connect("LoginSucceeded", _on_login_succeeded)
		_internal_agent.connect("LoginFailed", _on_login_failed)
		_internal_agent.connect("LoggedOut", _on_logged_out)

# --- Signal Forwarding ---

func _on_login_state_changed(state: int, message: String) -> void:
	login_state_changed.emit(state, message)

func _on_login_succeeded() -> void:
	login_succeeded.emit()

func _on_login_failed(error_message: String) -> void:
	login_failed.emit(error_message)

func _on_logged_out() -> void:
	logged_out.emit()

# --- Properties ---

## Returns true if the user is currently authenticated with Bluesky.
func is_authenticated() -> bool:
	if not is_instance_valid(_internal_agent): return false
	return _internal_agent.IsAuthenticated

## Returns the current authentication state integer.
func get_auth_state() -> int:
	if not is_instance_valid(_internal_agent): return 0
	return _internal_agent.CurrentAuthState

# --- Authentication API ---

## Starts the OAuth browser login flow. Listen for `login_succeeded` or `login_failed`.
func login_oauth(handle: String = "") -> void:
	if is_instance_valid(_internal_agent):
		_internal_agent.StartLoginOAuth(handle)

## Starts the App Password login flow. Listen for `login_succeeded` or `login_failed`.
func login_app_password(handle: String, app_password: String) -> void:
	if is_instance_valid(_internal_agent):
		_internal_agent.StartLoginAppPassword(handle, app_password)

## Cancels an ongoing login flow.
func cancel_login() -> void:
	if is_instance_valid(_internal_agent):
		_internal_agent.CancelLogin()

## Logs out and clears the saved session.
func logout() -> void:
	if is_instance_valid(_internal_agent):
		_internal_agent.Logout()

# --- Async Data Fetching API ---

## Fetches a user profile by handle.
func get_profile_async(handle: String) -> Variant:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	var promise = _internal_agent.Client.GetProfileAsync(handle)
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Error: ", promise.ErrorMessage)
		return null
	return promise.Result

## Fetches a random post.
func get_random_post_async() -> String:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return ""
	var promise = _internal_agent.Client.GetRandomPostAsync()
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Error: ", promise.ErrorMessage)
		return ""
	return promise.Result

## Fetches a post thread by its URI.
func get_post_thread_async(uri: String, depth: int = 10, parent_height: int = 10) -> Variant:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	var promise = _internal_agent.Client.GetPostThreadAsync(uri, depth, parent_height)
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Error: ", promise.ErrorMessage)
		return null
	return promise.Result

# --- Feeds API ---

## Creates a paginated feed of posts by a specific author.
func create_author_feed(handle: String, limit: int = 50) -> Variant:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	return _internal_agent.Client.CreateAuthorFeed(handle, limit)

## Creates a paginated feed of the authenticated user's timeline.
func create_timeline_feed(limit: int = 50) -> Variant:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	return _internal_agent.Client.CreateTimelineFeed(limit)

## Creates a paginated feed of users matching a search query.
func create_search_users_feed(query: String, limit: int = 50) -> Variant:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	return _internal_agent.Client.CreateSearchUsersFeed(query, limit)

## Creates a paginated feed of users followed by the specified handle.
func create_follows_feed(handle: String, limit: int = 50) -> Variant:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	return _internal_agent.Client.CreateFollowsFeed(handle, limit)

## Creates a paginated feed of followers for the specified handle.
func create_followers_feed(handle: String, limit: int = 50) -> Variant:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	return _internal_agent.Client.CreateFollowersFeed(handle, limit)
