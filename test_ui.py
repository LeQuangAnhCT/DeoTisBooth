"""Run with a real display, or xvfb-run -a python test_ui.py on Linux."""
import tempfile, time
from pathlib import Path
import app
with tempfile.TemporaryDirectory() as tmp:
    app.ROOT=Path(tmp)
    a=app.App(); a.update(); a.seconds.set(1); a.layout.set('Single 4x6'); a.start()
    deadline=time.monotonic()+10
    while a.busy and time.monotonic()<deadline:
        a.update();time.sleep(.03)
    assert not a.busy and a.result and a.result.exists(),a.note.get()
    for p in ('Event setup','Print layout','Gallery','Settings','Capture'):
        a.show(p);a.update();assert a.page==p
    a.reset();a.start();a.cancel();a.update();assert not a.busy and not a.photos
    a.quit_app()
print('UI: demo session, five pages and cancellation passed')
