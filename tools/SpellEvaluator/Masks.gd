extends SceneTree

# Use the same image decoder, bilinear filter and alpha threshold as BossSprites.
func _initialize():
    var file := OS.get_cmdline_user_args()[0]
    var jobs = JSON.parse_string(FileAccess.get_file_as_string(file))
    for job in jobs:
        var image := Image.load_from_file(job.path)
        if image == null or image.is_empty():
            printerr(job.path)
            quit(1)
            return
        # Match Math.Round (ties to even) in BossSprites.ScaleToHeight.
        var width := float(image.get_width()) * float(job.height) / image.get_height()
        var w := floori(width)
        if width - w > 0.5 or (width - w == 0.5 and w % 2 == 1):
            w += 1
        image.resize(max(1, w), int(job.height), Image.INTERPOLATE_BILINEAR)
        var mask := FileAccess.open(job.output, FileAccess.WRITE)
        mask.store_32(image.get_width())
        mask.store_32(image.get_height())
        for y in image.get_height():
            for x in image.get_width():
                mask.store_8(1 if image.get_pixel(x,y).a8 > 127 else 0)
        mask.close()
    quit()
