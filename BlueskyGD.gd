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

## Returns the Decentralized Identifier (DID) of the currently authenticated user.
func get_authenticated_did() -> String:
	if not is_instance_valid(_internal_agent): return ""
	return _internal_agent.AuthenticatedDid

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

## Fetches the currently authenticated user's profile asynchronously.
func get_authenticated_profile_async() -> Variant:
	var did = get_authenticated_did()
	if did == "": return null
	return await get_profile_async(did)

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

# --- Async Data Mutation API ---

## Creates a new text post. Returns the URI string on success.
func create_post_async(text: String) -> String:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return ""
	var promise = _internal_agent.Client.CreatePostAsync(text)
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Error: ", promise.ErrorMessage)
		return ""
	return promise.Result

## Likes a specific GodotBSPost. Returns the like URI string on success.
func like_post_async(post: Variant) -> String:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return ""
	var promise = _internal_agent.Client.LikePostAsync(post)
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Error: ", promise.ErrorMessage)
		return ""
	return promise.Result

## Reposts a specific GodotBSPost. Returns the repost URI string on success.
func repost_async(post: Variant) -> String:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return ""
	var promise = _internal_agent.Client.RepostAsync(post)
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Error: ", promise.ErrorMessage)
		return ""
	return promise.Result

## Deletes a specific post by URI. Returns true on success.
func delete_post_async(uri: String) -> bool:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return false
	var promise = _internal_agent.Client.DeletePostAsync(uri)
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Error: ", promise.ErrorMessage)
		return false
	return promise.Result

# --- Media Fetching API ---

## Downloads an image from a URL and converts it into a ready-to-use Godot Texture2D asynchronously.
func download_texture_async(url: String) -> Texture2D:
	if not is_instance_valid(_internal_agent) or not is_instance_valid(_internal_agent.Client): return null
	if url == "": return null
	
	var promise = _internal_agent.Client.DownloadImageAsync(url)
	
	while not promise.IsCompleted:
		await get_tree().process_frame
		
	if promise.ErrorMessage != "":
		printerr("Bluesky Texture Download Error: ", promise.ErrorMessage)
		return null
		
	var bytes: PackedByteArray = promise.Result
	if bytes.is_empty():
		return null
		
	var image = Image.new()
	var err = ERR_FILE_UNRECOGNIZED
	
	# Detect image format from magic bytes to avoid native Godot C++ console spam on failures
	if bytes.size() > 8 and bytes[0] == 0x89 and bytes[1] == 0x50 and bytes[2] == 0x4E and bytes[3] == 0x47:
		err = image.load_png_from_buffer(bytes)
	elif bytes.size() > 3 and bytes[0] == 0xFF and bytes[1] == 0xD8 and bytes[2] == 0xFF:
		err = image.load_jpg_from_buffer(bytes)
	elif bytes.size() > 12 and bytes[0] == 0x52 and bytes[1] == 0x49 and bytes[2] == 0x46 and bytes[3] == 0x46 and bytes[8] == 0x57 and bytes[9] == 0x45 and bytes[10] == 0x42 and bytes[11] == 0x50:
		err = image.load_webp_from_buffer(bytes)
		
	if err != OK:
		printerr("Bluesky Texture Error: Failed to parse bytes into a Godot Image. Unknown or corrupted format.")
		return null
		
	return ImageTexture.create_from_image(image)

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
