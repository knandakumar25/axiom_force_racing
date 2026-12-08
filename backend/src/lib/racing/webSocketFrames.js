/**
 * The parts of RFC 6455 the race relay needs: the opening handshake and single-frame messages.
 * Fragmented messages are not reassembled.
 */
import { createHash } from 'node:crypto';

const WS_MAGIC = '258EAFA5-E914-47DA-95CA-C5AB0DC85B11';

/**
 * The largest message a client may send. The game's biggest, a join listing every circuit layout,
 * is under 1 KiB.
 */
export const MAX_PAYLOAD = 4096;

/** Close status codes from RFC 6455 section 7.4.1. */
export const CloseCode = Object.freeze({ PROTOCOL_ERROR: 1002, TOO_BIG: 1009 });

/** Frame types the relay reads or writes. */
export const Opcode = Object.freeze({ TEXT: 0x1, CLOSE: 0x8, PING: 0x9, PONG: 0xA });

/**
 * The HTTP response that switches a connection to WebSocket.
 * @param {string} key the client's `Sec-WebSocket-Key` header
 */
export function handshakeResponse(key) {
  const accept = createHash('sha1').update(`${key}${WS_MAGIC}`).digest('base64');
  return 'HTTP/1.1 101 Switching Protocols\r\n'
    + 'Upgrade: websocket\r\n'
    + 'Connection: Upgrade\r\n'
    + `Sec-WebSocket-Accept: ${accept}\r\n\r\n`;
}

/**
 * Build one unmasked server frame.
 * @param {number} opcode
 * @param {Buffer} payload
 */
export function encodeFrame(opcode, payload) {
  const len = payload.length;
  let header;
  if (len < 126) {
    header = Buffer.alloc(2);
    header[1] = len;
  } else if (len < 65536) {
    header = Buffer.alloc(4);
    header[1] = 126;
    header.writeUInt16BE(len, 2);
  } else {
    header = Buffer.alloc(10);
    header[1] = 127;
    header.writeBigUInt64BE(BigInt(len), 2);
  }
  header[0] = 0x80 | opcode;
  return Buffer.concat([header, payload]);
}

/**
 * Read the first complete client frame from a receive buffer. A frame that is unmasked, or that
 * announces more than {@link MAX_PAYLOAD} bytes, is refused from its header alone, so an oversized
 * message is never buffered.
 * @param {Buffer} buffer bytes received and not yet consumed
 * @returns {{opcode: number, payload: Buffer, rest: Buffer} | {error: number} | null} null until a whole
 *   frame has arrived; `error` is the close code for a refused frame; otherwise `payload` is an unmasked
 *   copy and `rest` is what follows the frame
 */
export function readFrame(buffer) {
  if (buffer.length < 2) return null;
  const opcode = buffer[0] & 0x0f;
  // RFC 6455 section 5.1: every client frame is masked.
  if ((buffer[1] & 0x80) === 0) return { error: CloseCode.PROTOCOL_ERROR };
  let length = buffer[1] & 0x7f;
  let offset = 2;
  if (length === 126) {
    if (buffer.length < 4) return null;
    length = buffer.readUInt16BE(2);
    offset = 4;
  } else if (length === 127) {
    if (buffer.length < 10) return null;
    length = Number(buffer.readBigUInt64BE(2));
    offset = 10;
  }
  if (length > MAX_PAYLOAD) return { error: CloseCode.TOO_BIG };
  const start = offset + 4;
  if (buffer.length < start + length) return null;
  const payload = Buffer.from(buffer.subarray(start, start + length));
  const mask = buffer.subarray(offset, start);
  for (let i = 0; i < payload.length; i++) payload[i] ^= mask[i % 4];
  return { opcode, payload, rest: buffer.subarray(start + length) };
}
