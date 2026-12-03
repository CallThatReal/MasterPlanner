# Copyright (C) 2026 MasterPlanner contributors.
# SPDX-License-Identifier: GPL-3.0-or-later

extends Node

# Attach to an empty scene and run headless. This fixture needs no game assets.
func _ready():
    var objective = RichTextLabel.new()
    objective.bbcode_enabled = true
    objective.scroll_active = false
    objective.autowrap_mode = TextServer.AUTOWRAP_ARBITRARY
    objective.visible_characters_behavior = TextServer.VC_CHARS_AFTER_SHAPING
    add_child(objective)

    var pixels = Image.create_empty(16, 16, false, Image.FORMAT_RGBA8)
    pixels.fill(Color.GOLD)
    objective.append_text("[color=gold]1,200[/color] ")
    objective.add_image(ImageTexture.create_from_image(pixels), 16, 16)
    objective.append_text(" [b]Wildebeast Weapons[/b]")
    var full_length = objective.get_total_character_count()

    var available_width = 126.0
    var ellipsis_width = 16.0
    objective.size = Vector2(available_width - ellipsis_width, 30)
    var first_line = objective.get_line_range(0)
    var line_width = objective.get_line_width(0)
    var line_height = objective.get_line_height(0)
    objective.visible_characters = first_line.y
    objective.size.y = line_height

    if objective.get_line_count() < 2 or first_line.y < 11 or first_line.y >= full_length:
        push_error("Expected the gold quantity, inline icon and part of the bold name on the visible line.")
        get_tree().quit(1)
        return
    if line_width <= 0 or line_width + ellipsis_width > available_width:
        push_error("Expected the native first line and ellipsis to fit in the objective width.")
        get_tree().quit(1)
        return
    print("PASS formatted mastery objective keeps a nonempty native prefix before the ellipsis")
    get_tree().quit(0)
