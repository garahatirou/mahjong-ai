"""JSON Lines entry point for Python 3.7+."""
import argparse
import json
import sys
from strategy import choose


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--config", default="Config/basic.json")
    with open(parser.parse_args().config, encoding="utf-8-sig") as file:
        config = json.load(file)["strategy"]
    rules = {}
    for line in sys.stdin.buffer:
        msg = json.loads(line)
        if msg["type"] == "match_end":
            break
        if msg["type"] == "match_start":
            rules = msg["rules"]
        if msg["type"] == "action_request":
            action = choose(msg, config, rules)
            print(json.dumps({"type": "action_response", "request_id": msg["request_id"],
                              "action_id": action["id"]}), flush=True)


if __name__ == "__main__":
    main()
