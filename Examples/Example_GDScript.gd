extends Node
## Example_GDScript.gd
## Demonstrates how to use the BadGodotSky plugin using native GDScript concepts.
## Attach this script to a Node in your scene to test!

func _ready() -> void:
    # 0. Check if the GDScript Autoload wrapper is active
    if not Engine.has_singleton("BlueskyGD"):
        printerr("Example_GDScript: BlueskyGD Autoload not found! Ensure the badgodotsky plugin is enabled.")
        return
        
    # 1. Connect to the Authentication signals using the BlueskyGD Autoload wrapper.
    BlueskyGD.login_succeeded.connect(_on_login_succeeded)
    BlueskyGD.login_failed.connect(_on_login_failed)

    # 2. Trigger the OAuth2 Login flow (This will open the user's web browser).
    print("Attempting Bluesky Login...")
    BlueskyGD.login_oauth()

func _on_login_succeeded() -> void:
    print("Success! Logged in natively.")
    
    # 3. Fetch a user's profile asynchronously.
    # The GDScript wrapper handles the background thread natively.
    var profile = await BlueskyGD.get_profile_async("bsky.app")
    if profile:
        print("Profile Name: ", profile.DisplayName)
        print("Followers: ", profile.FollowersCount)
        print("Status: ", profile.Description)
        
    # 4. Fetch a paginated feed of posts from the official 'bsky.app' account.
    print("Fetching recent posts...")
    var feed = BlueskyGD.create_author_feed("bsky.app", 50)
    
    if feed:
        # Request the first 5 posts. This returns a GodotPromise object.
        var promise = feed.fetch_next_page(5)
        
        # 5. Polling Loop: Safely wait for the C# background network request to finish natively.
        # This completely guarantees memory safety across Godot 4's C#/GDScript Sandbox threshold. 
        while not promise.IsCompleted:
            await get_tree().process_frame
            
        # 6. Check for server failures natively from the payload struct!
        if promise.ErrorMessage != "":
            printerr("Error fetching feed: ", promise.ErrorMessage)
            return 
            
        var posts = promise.Result
        for post in posts:
            print("- ", post.Text)

func _on_login_failed(error: String) -> void:
    printerr("Failed to login: ", error)
