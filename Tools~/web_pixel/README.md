# Pixel editor tools

Configure pixel_store with documentDir, spriteDir, artDir, presets and palettes for a consumer project. Serve pixel_editor.html with BMC_PIXEL_CONFIG before the editor script for custom endpoints. pixel_mcp.py uses PIXEL_EDITOR_URL; the default is the local editor. BrowserRelay holds browser sessions and request queues for both pixel and scene editors; game-specific save and publishing handlers stay with the consumer.
