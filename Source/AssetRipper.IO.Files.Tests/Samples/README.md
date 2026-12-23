`arknights-2.5.04-custom-compression.unityfs` is the public UnityPy Arknights sample
`a1dd7f06fc870d5df6ccb483c7cd5686.bin`, published with commit
`781badde6d636f101279fef76f461bb8dd0e1ffc` in the UnityPy repository.

SHA-256 `5b4581aabfd58fff63017e178536ceec2a7ce8cbb93e4abaf16d3b42e98f6305`

The sample's UnityFS metadata declares compression type 4 for its storage blocks.
Those blocks use the Arknights custom LZ4 token and offset layout covered by the
regression test. This fixture does not establish support for standard LZHAM data.
