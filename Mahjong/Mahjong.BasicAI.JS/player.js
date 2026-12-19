"use strict";
const fs = require("node:fs");
const readline = require("node:readline");
const {choose} = require("./strategy");

const flag = process.argv.indexOf("--config", 2);
const file = flag < 0 ? "Config/basic.json" : process.argv[flag + 1];
const config = JSON.parse(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, "")).strategy;
const input = readline.createInterface({input: process.stdin, crlfDelay: Infinity});
let rules = {};
input.on("line", line => {
    const msg = JSON.parse(line);
    if (msg.type === "match_end") {
        input.close();
        process.stdin.unref();
    }
    if (msg.type === "match_start") rules = msg.rules;
    if (msg.type === "action_request") {
        const action = choose(msg, config, rules);
        console.log(JSON.stringify({type: "action_response", request_id: msg.request_id, action_id: action.id}));
    }
});
