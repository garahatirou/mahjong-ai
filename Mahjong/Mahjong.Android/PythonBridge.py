import json
from concurrent import interpreters

_players = {}

_setup = '''
import json, runpy, sys, time

def _limit(frame, event, arg):
    if time.monotonic() >= _deadline:
        raise TimeoutError("Python AI timed out")
    return _limit

_deadline = time.monotonic() + _timeout
sys.settrace(_limit)
try:
    if _path.endswith(".zip"):
        sys.path.insert(0, _path)
        from player import on_message
    else:
        on_message = runpy.run_path(_path)["on_message"]
    if not callable(on_message):
        raise TypeError("on_message must be callable")
finally:
    sys.settrace(None)
'''

_receive = '''
_deadline = time.monotonic() + _timeout
sys.settrace(_limit)
try:
    _reply = json.dumps(on_message(json.loads(_message)), ensure_ascii=False)
    _queue.put(_reply)
finally:
    sys.settrace(None)
'''


def start(seat, path, timeout):
    interpreter = interpreters.create()
    queue = interpreters.create_queue()
    try:
        interpreter.prepare_main(_path=path, _timeout=timeout, _queue=queue)
        interpreter.exec(_setup)
    except BaseException:
        interpreter.close()
        raise
    _players[seat] = interpreter, queue


def receive(seat, message):
    interpreter, queue = _players[seat]
    interpreter.prepare_main(_message=message)
    interpreter.exec(_receive)
    return queue.get_nowait()


def close(seat):
    player = _players.pop(seat, None)
    if player:
        player[0].close()


def dispatch(operation, *args):
    try:
        value = {"start": start, "receive": receive, "close": close}[operation](*args)
        return json.dumps({"value": value})
    except BaseException as ex:
        return json.dumps({"error": str(ex), "code": "timeout" if "TimeoutError: Python AI timed out" in str(ex) else "python"})
