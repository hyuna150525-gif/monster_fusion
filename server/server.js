// Monster Fusion multiplayer relay (Render).
// Rooms of up to 3 players. The server assigns each player a slot (0-2), stamps every message with the
// sender's slot ("s") and relays it to the rest of the room ("to" = one slot only). Game logic lives in the
// clients; the lowest slot in a room acts as host for boss battles.
const express = require("express");
const http = require("http");
const WebSocket = require("ws");

const MAX_PLAYERS = 3;
const app = express();
const server = http.createServer(app);
const wss = new WebSocket.Server({ server, maxPayload: 256 * 1024 });

/** room code -> array of MAX_PLAYERS sockets (null = free slot) */
const rooms = new Map();

app.get("/", (req, res) => {
  let players = 0;
  for (const r of rooms.values()) players += r.filter(Boolean).length;
  res.send(`Monster Fusion Server is Running! rooms ${rooms.size}, players ${players}`);
});

function send(socket, obj) {
  if (socket && socket.readyState === WebSocket.OPEN) socket.send(typeof obj === "string" ? obj : JSON.stringify(obj));
}

function roster(code) {
  const room = rooms.get(code);
  if (!room) return;
  const peers = [];
  room.forEach((c, s) => { if (c) peers.push({ s, name: c.playerName }); });
  room.forEach((c) => send(c, { t: "roster", peers }));
}

function leave(socket) {
  const code = socket.room;
  if (code === undefined) return;
  const room = rooms.get(code);
  socket.room = undefined;
  if (!room) return;
  if (room[socket.slot] === socket) room[socket.slot] = null;
  if (room.every((c) => !c)) rooms.delete(code);
  else roster(code);
}

wss.on("connection", (socket) => {
  socket.isAlive = true;
  socket.on("pong", () => { socket.isAlive = true; });

  socket.on("message", (data) => {
    let msg;
    try { msg = JSON.parse(data.toString()); } catch { return; }
    if (!msg || typeof msg.t !== "string") return;

    if (msg.t === "join") {
      leave(socket);
      const code = String(msg.room || "").trim().slice(0, 16) || "lobby";
      if (!rooms.has(code)) rooms.set(code, new Array(MAX_PLAYERS).fill(null));
      const room = rooms.get(code);
      const slot = room.findIndex((c) => !c);
      if (slot < 0) { send(socket, { t: "full", room: code }); return; }
      room[slot] = socket;
      socket.room = code; socket.slot = slot;
      socket.playerName = String(msg.name || "연구원").slice(0, 20);
      send(socket, { t: "welcome", s: slot, room: code });
      roster(code);
      console.log(`join ${code} slot ${slot} (${socket.playerName})`);
      return;
    }
    if (msg.t === "leave") { leave(socket); return; }

    const room = rooms.get(socket.room);
    if (!room) return;
    msg.s = socket.slot;                                  // the sender can't pretend to be someone else
    const out = JSON.stringify(msg);
    const to = Number.isInteger(msg.to) ? msg.to : -1;
    room.forEach((c, s) => {
      if (!c || c === socket) return;
      if (to >= 0 && s !== to) return;
      send(c, out);
    });
  });

  socket.on("close", () => leave(socket));
  socket.on("error", () => leave(socket));
});

// drop dead connections and keep the Render proxy from closing idle sockets
setInterval(() => {
  wss.clients.forEach((socket) => {
    if (!socket.isAlive) { leave(socket); return socket.terminate(); }
    socket.isAlive = false;
    socket.ping();
  });
}, 25000);

const PORT = process.env.PORT || 3000;
server.listen(PORT, "0.0.0.0", () => {
  console.log(`Server running on port ${PORT}`);
});
