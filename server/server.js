
const express = require("express");
const http = require("http");
const WebSocket = require("ws");

const app = express();
const server = http.createServer(app);
const wss = new WebSocket.Server({ server });

app.get("/", (req, res) => {
  res.send("Monster Fusion Server is Running!");
});

wss.on("connection", (socket) => {
  console.log("Player connected!");

  socket.on("message", (message) => {
    // Send received messages to other players
    wss.clients.forEach((client) => {
      if (
        client !== socket &&
        client.readyState === WebSocket.OPEN
      ) {
        client.send(message.toString());
      }
    });
  });

  socket.on("close", () => {
    console.log("Player disconnected!");
  });
});

const PORT = process.env.PORT || 3000;

server.listen(PORT, "0.0.0.0", () => {
  console.log(`Server running on port ${PORT}`);
});
