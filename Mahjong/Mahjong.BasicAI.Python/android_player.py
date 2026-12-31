"""Android entry point. Pack as player.py with strategy.py, mahjong.py and basic.json."""
import json
from strategy import choose

config = json.loads(__loader__.get_data(__file__.rsplit('/', 1)[0] + '/basic.json'))['strategy']
rules = {}


def on_message(msg):
    global rules
    if msg['type'] == 'match_start':
        rules = msg['rules']
    if msg['type'] == 'action_request':
        action = choose(msg, config, rules)
        return {'type': 'action_response', 'request_id': msg['request_id'], 'action_id': action['id']}
    return None
