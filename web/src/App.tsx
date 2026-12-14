import { AppShell, Button, Container, Group, Title } from '@mantine/core'
import { NavLink, Route, Routes } from 'react-router'
import { OrdersPage } from './orders/OrdersPage'
import { ProductsPage } from './products/ProductsPage'

export default function App() {
  return (
    <AppShell header={{ height: 60 }} padding="md">
      <AppShell.Header>
        <Container size="lg" h="100%">
          <Group h="100%" justify="space-between" wrap="nowrap">
            <Title order={3} fz={{ base: 'h4', sm: 'h3' }} style={{ whiteSpace: 'nowrap' }}>
              Órdenes de pago
            </Title>
            <Group gap="xs" wrap="nowrap">
              <Button component={NavLink} to="/" end variant="subtle" size="compact-md">
                Productos
              </Button>
              <Button component={NavLink} to="/orders" variant="subtle" size="compact-md">
                Órdenes
              </Button>
            </Group>
          </Group>
        </Container>
      </AppShell.Header>
      <AppShell.Main>
        <Container size="lg">
          <Routes>
            <Route path="/" element={<ProductsPage />} />
            <Route path="/orders" element={<OrdersPage />} />
          </Routes>
        </Container>
      </AppShell.Main>
    </AppShell>
  )
}
