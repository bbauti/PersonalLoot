"""Bad connection between the two copies: python3 lag.py <listen> <to> <ms each way> <jitter ms> <loss %>"""
import asyncio, random, sys

listen, to, delay, jitter, loss = int(sys.argv[1]), int(sys.argv[2]), *(float(a) for a in sys.argv[3:6])
loop = asyncio.new_event_loop()
links, count = {}, [0, 0]


def later(send, data, address):
    count[0] += 1
    if random.random() * 100 < loss:
        count[1] += 1
        return
    loop.call_later(max(0, delay + random.uniform(-jitter, jitter)) / 1000, send, data, address)


class Back(asyncio.DatagramProtocol):
    def __init__(self, client):
        self.client = client

    def datagram_received(self, data, _):
        later(front.sendto, data, self.client)


class Front(asyncio.DatagramProtocol):
    def datagram_received(self, data, client):
        loop.create_task(self.forward(data, client))

    async def forward(self, data, client):
        if client not in links:
            links[client] = asyncio.ensure_future(loop.create_datagram_endpoint(lambda: Back(client), remote_addr=("127.0.0.1", to)))
        transport, _ = await links[client]
        later(transport.sendto, data, None)


async def report():
    while True:
        await asyncio.sleep(30)
        print(f"{count[0]} packets, {count[1]} lost", flush=True)

front, _ = loop.run_until_complete(loop.create_datagram_endpoint(Front, local_addr=("127.0.0.1", listen)))
loop.create_task(report())
loop.run_forever()
