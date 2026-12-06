import { Link, useLocation } from 'react-router';
import { EmptyState } from '../components/EmptyState';

export const NotFoundPage = () => {
  const location = useLocation();
  return (
    <div className="dashi-page">
      <EmptyState
        icon="clean"
        title="This bowl is empty"
        description={
          <>
            Nothing is served at <code>{location.pathname}</code>.
          </>
        }
        action={<Link to="/">Back to the start</Link>}
      />
    </div>
  );
};
